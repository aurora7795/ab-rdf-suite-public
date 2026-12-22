using System.Globalization;
using System.Text;

namespace AbRdfSuite.Ariadne.Eql;

/// <summary>
/// Parses EQL into Ariadne XML. This is a hand-written recursive-descent parser for the grammar of the legacy
/// <c>Parser.y</c>; the output matches the legacy parser for every golden case, except where ADR 0005 and
/// <c>docs/eql-grammar.md</c> list a deliberate fix.
/// </summary>
public sealed class EqlParser
{
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\" ?>";

    private readonly List<EqlToken> _tokens;
    private int _position;

    private EqlParser(List<EqlToken> tokens)
    {
        _tokens = tokens;
    }

    /// <summary>Parses one EQL statement.</summary>
    /// <param name="statement">The statement. A closing semicolon is optional.</param>
    /// <returns>The Ariadne XML document, on one line.</returns>
    /// <exception cref="EqlSyntaxException">The statement is not valid EQL.</exception>
    public static string Parse(string statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        var parser = new EqlParser(EqlLexer.Tokenize(statement));
        var body = parser.ParseStatement();
        parser.Expect("EOF");
        return Declaration + body;
    }

    private EqlToken Current => _tokens[_position];

    private EqlToken Peek(int offset = 1) => _tokens[Math.Min(_position + offset, _tokens.Count - 1)];

    private bool Is(string kind) => Current.Kind == kind;

    private bool Accept(string kind)
    {
        if (!Is(kind))
        {
            return false;
        }

        _position++;
        return true;
    }

    private EqlToken Expect(string kind)
    {
        if (!Is(kind))
        {
            throw Error(kind);
        }

        return _tokens[_position++];
    }

    private EqlSyntaxException Error(params string[] expected)
    {
        var message = $"Syntax error, unexpected {Current.Kind}" + (expected.Length > 0 ? ", expecting " + string.Join(" or ", expected) : string.Empty);
        return new EqlSyntaxException(message, Current.Text, Current.Line, Current.Column);
    }

    private static string Text(string value) => value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    private static string Attr(string value) => Text(value).Replace("\"", "&quot;", StringComparison.Ordinal);

    private string ParseStatement()
    {
        if (Is("BEGIN"))
        {
            _position++;
            Expect("TRANSACTION");
            Expect("IN");
            var url = Expect("URL").Text;
            Accept(";");
            return $"<Transactions><BeginTransaction>{Text(url)}</BeginTransaction></Transactions>";
        }

        if (Is("END"))
        {
            _position++;
            Expect("TRANSACTION");
            Accept(";");
            return "<Transactions><EndTransaction></EndTransaction></Transactions>";
        }

        var (wrapper, body) = Is("SELECT") ? ("SearchQueries", ParseQueries()) : ParseDefinitionOrManipulation();
        Expect(";");
        return $"<{wrapper}>{body}</{wrapper}>";
    }

    private (string Wrapper, string Body) ParseDefinitionOrManipulation()
    {
        var verb = Current.Kind;
        if (verb is not ("CREATE" or "ALTER" or "DELETE" or "DESCRIBE" or "LIST" or "UPDATE"))
        {
            throw Error("CREATE", "ALTER", "DELETE", "DESCRIBE", "LIST", "UPDATE", "SELECT", "BEGIN", "END");
        }

        _position++;
        var noun = Current.Kind;
        switch (verb, noun)
        {
            case ("CREATE", "ENTITY_TYPE"):
                _position++;
                return ("EntityDefinition", $"<CreateEntityType>{EntityTypeName()}{EntityTypeDefinition()}</CreateEntityType>");
            case ("ALTER", "ENTITY_TYPE"):
                _position++;
                return ("EntityDefinition", $"<AlterEntityType>{EntityTypeName()}{AlterEntityTypeList()}</AlterEntityType>");
            case ("DELETE", "ENTITY_TYPE"):
                _position++;
                return ("EntityDefinition", $"<DeleteEntityType>{EntityTypeName()}</DeleteEntityType>");
            case ("DESCRIBE", "ENTITY_TYPE"):
                _position++;
                return ("EntityDefinition", $"<DescribeEntityType>{EntityTypeName()}</DescribeEntityType>");
            case ("DESCRIBE", "ATTRIBUTE"):
                _position++;
                return ("EntityDefinition", DescribeAttribute());
            case ("LIST", "ALL_ENTITY_TYPES"):
                _position++;
                return ("EntityDefinition", "<ListEntityTypes/>");
            case ("CREATE", "DIRECTIONAL_LINK_TYPE"):
                _position++;
                return ("LinkDefinition", $"<CreateDirectionalLinkType>{LinkTypeName()}{LinkTypeDefinition()}</CreateDirectionalLinkType>");
            case ("CREATE", "NON_DIRECTIONAL_LINK_TYPE"):
                _position++;
                return ("LinkDefinition", $"<CreateNonDirectionalLinkType>{LinkTypeName()}{LinkTypeDefinition()}</CreateNonDirectionalLinkType>");
            case ("ALTER", "LINK_TYPE"):
                _position++;
                return ("LinkDefinition", $"<AlterLinkType>{LinkTypeName()}{AlterLinkTypeList()}</AlterLinkType>");
            case ("DELETE", "LINK_TYPE"):
                _position++;
                return ("LinkDefinition", $"<DeleteLinkType>{LinkTypeName()}</DeleteLinkType>");
            case ("DESCRIBE", "LINK_TYPE"):
                _position++;
                return ("LinkDefinition", $"<DescribeLinkType>{LinkTypeName()}</DescribeLinkType>");
            case ("LIST", "ALL_LINK_TYPES"):
                _position++;
                return ("LinkDefinition", "<ListLinkTypes/>");
            case ("CREATE", "ENTITY"):
                _position++;
                return ("EntityManipulation", CreateEntity());
            case ("UPDATE", "ENTITY"):
                _position++;
                return ("EntityManipulation", $"<UpdateEntity>{EntityTypeName()}{UpdateEntityDefinition()}{Selection()}</UpdateEntity>");
            case ("DELETE", "ENTITY"):
                _position++;
                return ("EntityManipulation", $"<DeleteEntity>{EntityTypeName()}{Selection()}</DeleteEntity>");
            case ("CREATE", "LINK"):
                _position++;
                return ("LinkManipulation", $"<CreateLink>{LinkTypeName()}{LinkEnds()}</CreateLink>");
            case ("DELETE", "LINK"):
                _position++;
                return ("LinkManipulation", $"<DeleteLink>{LinkTypeName()}{LinkEnds()}</DeleteLink>");
            case ("UPDATE", "LINK"):
                _position++;
                return ("LinkManipulation", UpdateLink());
            default:
                throw Error("ENTITY_TYPE", "ENTITY", "LINK", "LINK_TYPE", "ATTRIBUTE", "ALL_ENTITY_TYPES", "ALL_LINK_TYPES");
        }
    }

    // ----- names and values -----

    private string EntityTypeName() => $"<EntityTypeUrl>{Text(IdOrUrl())}</EntityTypeUrl>";

    private string LinkTypeName() => $"<LinkTypeUrl>{Text(IdOrUrl())}</LinkTypeUrl>";

    private string IdOrUrl()
    {
        if (Is("ID") || Is("URL"))
        {
            return _tokens[_position++].Text;
        }

        throw Error("ID", "URL");
    }

    /// <summary>An attribute name: an identifier, UID or URL.</summary>
    private string Attribute()
    {
        if (Is("UID"))
        {
            _position++;
            return "UID";
        }

        return IdOrUrl();
    }

    private string Id() => Expect("ID").Text;

    /// <summary>A value: identifier, number, quoted string or %alias.name. Quoted strings keep their quotes.</summary>
    private string Value()
    {
        var token = Current;
        switch (token.Kind)
        {
            case "ID":
            case "INT32":
            case "STRING":
                _position++;
                return token.Text;
            case "FLOAT":
                _position++;
                return EqlLexer.Float(token.Text);
            case "%":
                _position++;
                var alias = Id();
                Expect(".");
                return "%" + alias + "." + Id();
            default:
                throw Error("ID", "INT32", "FLOAT", "STRING", "%");
        }
    }

    /// <summary>An instance: a value, <c>%alias.UID</c> or a URL.</summary>
    private string Instance()
    {
        if (Is("URL"))
        {
            return _tokens[_position++].Text;
        }

        if (Is("%") && Peek(2).Kind == "." && Peek(3).Kind == "UID")
        {
            _position++;
            var alias = Id();
            Expect(".");
            Expect("UID");
            return "%" + alias + ".UID";
        }

        return Value();
    }

    private string DataType()
    {
        var text = Current.Kind switch
        {
            "STRING" => "string",
            "DATETIME" => "dateTime",
            "INTEGER" => "integer",
            "DECIMAL" => "decimal",
            "FLOAT" => "float",
            "DOUBLE" => "double",
            "BOOLEAN" => "boolean",
            _ => throw Error("STRING", "DATETIME", "INTEGER", "DECIMAL", "FLOAT", "DOUBLE", "BOOLEAN"),
        };
        _position++;
        return text;
    }

    // ----- entity type DDL -----

    private string EntityTypeDefinition()
    {
        var prefix = string.Empty;
        if (Accept("AS"))
        {
            Expect("SUBCLASSOF");
            prefix = $"<SubClassOf>{Text(Instance())}</SubClassOf>";
        }

        Expect("(");
        var attributes = AttributeDefinitions();
        Expect(")");
        return $"{prefix}<EntityAttributes>{attributes}</EntityAttributes>";
    }

    private string AttributeDefinitions()
    {
        var builder = new StringBuilder();
        do
        {
            var name = Attribute();
            builder.Append(CultureInfo.InvariantCulture, $"<EntityAttribute name=\"{Attr(name)}\" dataType=\"{DataType()}\"/>");
        }
        while (Accept(","));
        return builder.ToString();
    }

    private string AlterEntityTypeList()
    {
        var builder = new StringBuilder();
        do
        {
            switch (Current.Kind)
            {
                case "RENAMETO":
                    _position++;
                    builder.Append(CultureInfo.InvariantCulture, $"<RenameTo>{Text(Instance())}</RenameTo>");
                    break;
                case "ADDATTRIBUTES":
                    _position++;
                    Expect("(");
                    builder.Append(CultureInfo.InvariantCulture, $"<AddAttributes>{AttributeDefinitions()}</AddAttributes>");
                    Expect(")");
                    break;
                case "DROPATTRIBUTES":
                    _position++;
                    Expect("(");
                    builder.Append(CultureInfo.InvariantCulture, $"<DropAttributes>{AttributeDefinitions()}</DropAttributes>");
                    Expect(")");
                    break;
                case "MODIFYATTRIBUTES":
                    _position++;
                    Expect("(");
                    builder.Append(CultureInfo.InvariantCulture, $"<ModifyAttributes>{AttributeModifications()}</ModifyAttributes>");
                    Expect(")");
                    break;
                default:
                    throw Error("RENAMETO", "ADDATTRIBUTES", "DROPATTRIBUTES", "MODIFYATTRIBUTES");
            }
        }
        while (Accept(","));
        return builder.ToString();
    }

    private string AttributeModifications()
    {
        var builder = new StringBuilder();
        do
        {
            var name = Attribute();
            if (Accept("RENAMETO"))
            {
                builder.Append(CultureInfo.InvariantCulture, $"<EntityAttribute oldName=\"{Attr(name)}\" newName=\"{Attr(Attribute())}\"/>");
            }
            else if (Accept("ATTRIBUTEDATATYPECHANGE"))
            {
                builder.Append(CultureInfo.InvariantCulture, $"<EntityAttribute name=\"{Attr(name)}\" dataType=\"{DataType()}\"/>");
            }
            else
            {
                throw Error("RENAMETO", "ATTRIBUTEDATATYPECHANGE");
            }
        }
        while (Accept(","));
        return builder.ToString();
    }

    private string DescribeAttribute()
    {
        // The legacy parser always wrote this namespace; see docs/eql-grammar.md.
        var name = Instance();
        return $"<DescribeAttribute><Namespace>http://morsedata.com</Namespace><AttributeName>{Text(name)}</AttributeName></DescribeAttribute>";
    }

    // ----- link type DDL -----

    private string LinkTypeDefinition()
    {
        var subProperty = string.Empty;
        var separator = " ";
        if (Accept("AS"))
        {
            Expect("SUBPROPERTYOF");
            subProperty = $"<SubPropertyOf>{Text(Instance())}</SubPropertyOf>";
            separator = string.Empty;
        }

        Expect("LINKFROM");
        var from = Instance();
        Expect(",");
        Expect("LINKTO");
        var to = Instance();
        return $"{subProperty}<LinkFrom>{Text(from)}</LinkFrom>{separator}<LinkTo>{Text(to)}</LinkTo>";
    }

    private string AlterLinkTypeList()
    {
        var builder = new StringBuilder();
        do
        {
            switch (Current.Kind)
            {
                case "RENAMETO":
                    _position++;
                    builder.Append(CultureInfo.InvariantCulture, $"<RenameTo>{Text(Instance())}</RenameTo>");
                    break;
                case "MODIFY_DIRECTIONALITY":
                    _position++;
                    var direction = Current.Kind switch
                    {
                        "DIRECTIONAL" => "DIRECTIONAL",
                        "NON_DIRECTIONAL" => "NON_DIRECTIONAL",
                        _ => throw Error("DIRECTIONAL", "NON_DIRECTIONAL"),
                    };
                    _position++;
                    builder.Append(CultureInfo.InvariantCulture, $"<ModifyDirectionality>{direction}</ModifyDirectionality>");
                    break;
                case "ADDDOMAIN":
                case "DROPDOMAIN":
                case "ADDRANGE":
                case "DROPRANGE":
                    builder.Append("<Amendments>");
                    do
                    {
                        var tag = Current.Kind switch
                        {
                            "ADDDOMAIN" => "AddDomain",
                            "DROPDOMAIN" => "DropDomain",
                            "ADDRANGE" => "AddRange",
                            _ => "DropRange",
                        };
                        _position++;
                        builder.Append(CultureInfo.InvariantCulture, $"<{tag} name=\"{Attr(Instance())}\"/>");
                    }
                    while (Is(",") && Peek().Kind is "ADDDOMAIN" or "DROPDOMAIN" or "ADDRANGE" or "DROPRANGE" && Accept(","));
                    builder.Append("</Amendments>");
                    break;
                default:
                    throw Error("RENAMETO", "MODIFY_DIRECTIONALITY", "ADDDOMAIN", "DROPDOMAIN", "ADDRANGE", "DROPRANGE");
            }
        }
        while (Accept(","));
        return builder.ToString();
    }

    // ----- entity and link DML -----

    private string CreateEntity()
    {
        var name = EntityTypeName();
        Expect("(");
        var attributes = EntityAttributes();
        Expect(")");
        var parameter = string.Empty;
        if (Accept("QUERYAS"))
        {
            parameter = ParameterName();
        }

        var open = parameter.Length > 0 ? $"<CreateEntity queryAs = \"%{Attr(parameter)}\">" : "<CreateEntity>";
        return $"{open}{name}<EntityAttributes>{attributes}</EntityAttributes></CreateEntity>";
    }

    private string ParameterName()
    {
        Accept("%");
        return Id();
    }

    private string EntityAttributes()
    {
        var builder = new StringBuilder();
        do
        {
            var name = Attribute();
            builder.Append(CultureInfo.InvariantCulture, $"<EntityAttribute name=\"{Attr(name)}\" value=\"{Attr(Value())}\"/>");
        }
        while (Accept(","));
        return builder.ToString();
    }

    private string UpdateEntityDefinition()
    {
        Expect("SET");
        Expect("(");
        var attributes = EntityAttributes();
        Expect(")");
        return $"<EntityAttributes>{attributes}</EntityAttributes>";
    }

    private string LinkEnds()
    {
        Expect("LINKFROM");
        var from = Instance();
        Expect(",");
        Expect("LINKTO");
        var to = Instance();
        return $"<LinkFrom>{Text(from)}</LinkFrom><LinkTo>{Text(to)}</LinkTo>";
    }

    private string UpdateLink()
    {
        var name = LinkTypeName();
        Expect("LINKFROM");
        var from = Instance();
        Expect(",");
        Expect("LINKTO");
        var to = Instance();
        Expect(",");
        Expect("NEW_LINKFROM");
        var newFrom = Instance();
        Expect(",");
        Expect("NEW_LINKTO");
        var newTo = Instance();
        Expect(",");
        Expect("NEW_LINKNAME");
        var newName = Instance();
        return $"<UpdateLink>{name}<OldLinkFrom>{Text(from)}</OldLinkFrom><OldLinkTo>{Text(to)}</OldLinkTo><NewLinkFrom>{Text(newFrom)}</NewLinkFrom><NewLinkTo>{Text(newTo)}</NewLinkTo><NewLinkName>{Text(newName)}</NewLinkName></UpdateLink>";
    }

    // ----- queries -----

    private string ParseQueries()
    {
        var builder = new StringBuilder();
        while (true)
        {
            var query = Peek().Kind == "NETWORK" ? NetworkQuery() : Query();
            var open = "<SearchQuery>";
            if (Accept("QUERYAS"))
            {
                open = $"<SearchQuery queryAs = \"%{Attr(ParameterName())}\">";
            }

            builder.Append(open).Append(query).Append("</SearchQuery>");
            if (Is(",") && Peek().Kind == "SELECT")
            {
                _position++;
                continue;
            }

            return builder.ToString();
        }
    }

    private string Query()
    {
        Expect("SELECT");
        string select;
        if (Accept("*"))
        {
            select = "<Select><EntityAttributes><EntityAttribute><AttributeName>*</AttributeName></EntityAttribute></EntityAttributes></Select>";
        }
        else
        {
            var builder = new StringBuilder();
            do
            {
                builder.Append(SelectAttribute());
            }
            while (Is(",") && Peek().Kind != "SELECT" && Accept(","));
            select = $"<Select><EntityAttributes>{builder}</EntityAttributes></Select>";
        }

        Expect("FROM");
        var from = Is("URL") ? $"<EntityTypeUrl>{Text(Expect("URL").Text)}</EntityTypeUrl>" : $"<EntityTypeUrl>{Text(Id())}</EntityTypeUrl>";
        return $"{select}<From>{from}</From>{Selection()}";
    }

    private string SelectAttribute()
    {
        var first = Id();
        if (Accept("@"))
        {
            var alias = Id();
            Expect(".");
            return $"<EntityAttribute><NameSpace>{Text(first)}</NameSpace><Alias>{Text(alias)}</Alias><AttributeName>{Text(Id())}</AttributeName></EntityAttribute>";
        }

        if (Accept("."))
        {
            return $"<EntityAttribute><Alias>{Text(first)}</Alias><AttributeName>{Text(Id())}</AttributeName></EntityAttribute>";
        }

        return $"<EntityAttribute><AttributeName>{Text(first)}</AttributeName></EntityAttribute>";
    }

    private string NetworkQuery()
    {
        Expect("SELECT");
        Expect("NETWORK");
        Expect("IN");
        var url = Expect("URL").Text;
        Expect("FROM");
        var entities = new StringBuilder();
        void Entity()
        {
            var type = IdOrUrl();
            var alias = Is("ID") ? $"<Alias>{Text(Id())}</Alias>" : string.Empty;
            entities.Append(CultureInfo.InvariantCulture, $"<EntityType><EntityTypeUrl>{Text(type)}</EntityTypeUrl>{alias}</EntityType>");
        }

        // A network search names at least two entity types.
        Entity();
        Expect(",");
        Entity();
        while (Is(",") && Peek().Kind is "ID" or "URL")
        {
            _position++;
            Entity();
        }

        return $"<SearchNamespace>{Text(url)}</SearchNamespace><Select>Network</Select><From>{entities}</From>{Selection()}";
    }

    /// <summary>An optional <c>WHERE</c> part: filters, then network links.</summary>
    private string Selection()
    {
        if (!Accept("WHERE"))
        {
            return string.Empty;
        }

        string criteria;
        if (Accept("*"))
        {
            criteria = "1";
        }
        else
        {
            var filters = new StringBuilder();
            do
            {
                filters.Append(Filter());
            }
            while (Is(",") && Peek().Kind != "SELECT" && Accept(","));
            criteria = $"<Filters>{filters}</Filters>";
        }

        var links = new StringBuilder();
        while (Is("LINKFROM"))
        {
            links.Append(NetworkLink());
            if (!Accept("AND"))
            {
                break;
            }
        }

        return $"<Where>{criteria}{(links.Length > 0 ? $"<Links>{links}</Links>" : string.Empty)}</Where>";
    }

    private string NetworkLink()
    {
        Expect("LINKFROM");
        var kind = Current.Kind;
        if (kind is not ("DIRECTIONAL_LINK" or "NON_DIRECTIONAL_LINK" or "ELASTIC_LINK"))
        {
            throw Error("DIRECTIONAL_LINK", "NON_DIRECTIONAL_LINK", "ELASTIC_LINK");
        }

        _position++;
        var from = Id();
        Expect("TO");
        var to = Id();
        if (kind == "ELASTIC_LINK")
        {
            Expect("WITHIN");
            var hops = Expect("INT32").Text;
            Expect("HOPS");
            return $"<ElasticLink><LinkFrom>{Text(from)}</LinkFrom><LinkTo>{Text(to)}</LinkTo><MaxHops>{hops}</MaxHops></ElasticLink>";
        }

        Expect("=");
        var name = Id();
        var direction = kind == "DIRECTIONAL_LINK" ? "Directional" : "Non_Directional";
        return $"<FixedLink><LinkFrom>{Text(from)}</LinkFrom><LinkName>{Text(name)}</LinkName><LinkTo>{Text(to)}</LinkTo><Directionality>{direction}</Directionality></FixedLink>";
    }

    private string Filter()
    {
        var alias = string.Empty;
        if (Is("ID") && Peek().Kind == ".")
        {
            alias = $"<Alias>{Text(Id())}</Alias>";
            Expect(".");
        }

        var name = $"<AttributeName>{Text(Attribute())}</AttributeName>";
        if (Accept("BETWEEN"))
        {
            var low = Value();
            Expect("AND");
            var high = Value();
            return $"<Filter>{alias}{name}<Operator>BETWEEN</Operator><Values><AttributeValue>\"{Text(low)}\"</AttributeValue><AttributeValue>\"{Text(high)}\"</AttributeValue></Values></Filter>";
        }

        if (Is("IN") || (Is("NOT") && Peek().Kind is "IN" or "NOT"))
        {
            return $"<Filter>{alias}{name}{InList()}</Filter>";
        }

        var not = Accept("NOT") ? "NOT " : string.Empty;
        var op = Current.Kind switch
        {
            "=" => "EQUALITY",
            ">" => "GREATERTHAN",
            "<" => "LESSTHAN",
            "LIKE" => "LIKE",
            "SOUNDSLIKE" => "SOUNDSLIKE",
            _ => throw Error("=", ">", "<", "LIKE", "SOUNDSLIKE", "BETWEEN", "IN", "NOT"),
        };
        _position++;
        return $"<Filter>{alias}{name}<Operator>{not}{op}</Operator><AttributeValue>{Text(Value())}</AttributeValue></Filter>";
    }

    private string InList()
    {
        if (Accept("NOT"))
        {
            return "<Not>NOT</Not> " + InList();
        }

        Expect("IN");
        Expect("(");
        var values = new StringBuilder();
        do
        {
            values.Append(CultureInfo.InvariantCulture, $"<Value>\"{Text(Value())}\"</Value>");
        }
        while (Accept(","));
        Expect(")");
        return $"<Operator>IN</Operator><Values>{values}</Values>";
    }
}
