namespace AbRdfSuite.Ariadne.Eql;

/// <summary>
/// Parses EQL into a syntax tree (<see cref="EqlStatement"/>). This is a hand-written recursive-descent parser for the grammar of
/// the legacy <c>Parser.y</c>. <see cref="Parse"/> writes the tree as the legacy Ariadne XML with <see cref="EqlXmlWriter"/>, and the
/// result matches the legacy parser for every golden case, except where ADR 0005 and <c>docs/eql-grammar.md</c> list a deliberate fix.
/// </summary>
public sealed class EqlParser
{
    private readonly List<EqlToken> _tokens;
    private int _position;

    private EqlParser(List<EqlToken> tokens)
    {
        _tokens = tokens;
    }

    /// <summary>Parses one EQL statement into a syntax tree.</summary>
    /// <param name="statement">The statement. A closing semicolon is required except for <c>BEGIN TRANSACTION</c> and <c>END TRANSACTION</c>.</param>
    /// <returns>The statement.</returns>
    /// <exception cref="EqlSyntaxException">The statement is not valid EQL.</exception>
    public static EqlStatement ParseStatement(string statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        var parser = new EqlParser(EqlLexer.Tokenize(statement));
        var result = parser.Statement();
        parser.Expect("EOF");
        return result;
    }

    /// <summary>Parses one EQL statement into the legacy Ariadne XML.</summary>
    /// <param name="statement">The statement.</param>
    /// <returns>The Ariadne XML document, on one line.</returns>
    /// <exception cref="EqlSyntaxException">The statement is not valid EQL.</exception>
    public static string Parse(string statement) => EqlXmlWriter.Write(ParseStatement(statement));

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

    private EqlStatement Statement()
    {
        if (Is("BEGIN"))
        {
            _position++;
            Expect("TRANSACTION");
            Expect("IN");
            var url = Expect("URL").Text;
            Accept(";");
            return new EqlBeginTransaction(url);
        }

        if (Is("END"))
        {
            _position++;
            Expect("TRANSACTION");
            Accept(";");
            return new EqlEndTransaction();
        }

        var statement = Is("SELECT") ? ParseQueries() : ParseDefinitionOrManipulation();
        Expect(";");
        return statement;
    }

    private EqlStatement ParseDefinitionOrManipulation()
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
                return CreateEntityType();
            case ("ALTER", "ENTITY_TYPE"):
                _position++;
                return new EqlAlterEntityType(IdOrUrl(), AlterEntityTypeList());
            case ("DELETE", "ENTITY_TYPE"):
                _position++;
                return new EqlDeleteEntityType(IdOrUrl());
            case ("DESCRIBE", "ENTITY_TYPE"):
                _position++;
                return new EqlDescribeEntityType(IdOrUrl());
            case ("DESCRIBE", "ATTRIBUTE"):
                _position++;
                return new EqlDescribeAttributeType(Instance());
            case ("LIST", "ALL_ENTITY_TYPES"):
                _position++;
                return new EqlListEntityTypes();
            case ("CREATE", "DIRECTIONAL_LINK_TYPE"):
                _position++;
                return CreateLinkType(directional: true);
            case ("CREATE", "NON_DIRECTIONAL_LINK_TYPE"):
                _position++;
                return CreateLinkType(directional: false);
            case ("ALTER", "LINK_TYPE"):
                _position++;
                return new EqlAlterLinkType(IdOrUrl(), AlterLinkTypeList());
            case ("DELETE", "LINK_TYPE"):
                _position++;
                return new EqlDeleteLinkType(IdOrUrl());
            case ("DESCRIBE", "LINK_TYPE"):
                _position++;
                return new EqlDescribeLinkType(IdOrUrl());
            case ("LIST", "ALL_LINK_TYPES"):
                _position++;
                return new EqlListLinkTypes();
            case ("CREATE", "ENTITY"):
                _position++;
                return CreateEntity();
            case ("UPDATE", "ENTITY"):
                _position++;
                var updated = IdOrUrl();
                var set = UpdateEntityDefinition();
                return new EqlUpdateEntity(updated, set, Selection());
            case ("DELETE", "ENTITY"):
                _position++;
                var deleted = IdOrUrl();
                return new EqlDeleteEntity(deleted, Selection());
            case ("CREATE", "LINK"):
                _position++;
                var created = IdOrUrl();
                var (createFrom, createTo) = LinkEnds();
                return new EqlCreateLink(created, createFrom, createTo);
            case ("DELETE", "LINK"):
                _position++;
                var removed = IdOrUrl();
                var (removeFrom, removeTo) = LinkEnds();
                return new EqlDeleteLink(removed, removeFrom, removeTo);
            case ("UPDATE", "LINK"):
                _position++;
                return UpdateLink();
            default:
                throw Error("ENTITY_TYPE", "ENTITY", "LINK", "LINK_TYPE", "ATTRIBUTE", "ALL_ENTITY_TYPES", "ALL_LINK_TYPES");
        }
    }

    // ----- names and values -----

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

    private EqlCreateEntityType CreateEntityType()
    {
        var name = IdOrUrl();
        string? parent = null;
        if (Accept("AS"))
        {
            Expect("SUBCLASSOF");
            parent = Instance();
        }

        Expect("(");
        var attributes = AttributeDefinitions();
        Expect(")");
        return new EqlCreateEntityType(name, parent, attributes);
    }

    private List<EqlAttributeDefinition> AttributeDefinitions()
    {
        var attributes = new List<EqlAttributeDefinition>();
        do
        {
            var name = Attribute();
            attributes.Add(new EqlAttributeDefinition(name, DataType()));
        }
        while (Accept(","));
        return attributes;
    }

    private List<EqlEntityTypeChange> AlterEntityTypeList()
    {
        var changes = new List<EqlEntityTypeChange>();
        do
        {
            switch (Current.Kind)
            {
                case "RENAMETO":
                    _position++;
                    changes.Add(new EqlRenameEntityType(Instance()));
                    break;
                case "ADDATTRIBUTES":
                    _position++;
                    Expect("(");
                    changes.Add(new EqlAddAttributes(AttributeDefinitions()));
                    Expect(")");
                    break;
                case "DROPATTRIBUTES":
                    _position++;
                    Expect("(");
                    changes.Add(new EqlDropAttributes(AttributeDefinitions()));
                    Expect(")");
                    break;
                case "MODIFYATTRIBUTES":
                    _position++;
                    Expect("(");
                    changes.Add(new EqlModifyAttributes(AttributeModifications()));
                    Expect(")");
                    break;
                default:
                    throw Error("RENAMETO", "ADDATTRIBUTES", "DROPATTRIBUTES", "MODIFYATTRIBUTES");
            }
        }
        while (Accept(","));
        return changes;
    }

    private List<EqlAttributeModification> AttributeModifications()
    {
        var modifications = new List<EqlAttributeModification>();
        do
        {
            var name = Attribute();
            if (Accept("RENAMETO"))
            {
                modifications.Add(new EqlRenameAttributeType(name, Attribute()));
            }
            else if (Accept("ATTRIBUTEDATATYPECHANGE"))
            {
                modifications.Add(new EqlChangeAttributeDataType(name, DataType()));
            }
            else
            {
                throw Error("RENAMETO", "ATTRIBUTEDATATYPECHANGE");
            }
        }
        while (Accept(","));
        return modifications;
    }

    // ----- link type DDL -----

    private EqlCreateLinkType CreateLinkType(bool directional)
    {
        var name = IdOrUrl();
        string? subProperty = null;
        if (Accept("AS"))
        {
            Expect("SUBPROPERTYOF");
            subProperty = Instance();
        }

        Expect("LINKFROM");
        var from = Instance();
        Expect(",");
        Expect("LINKTO");
        var to = Instance();
        return new EqlCreateLinkType(name, directional, subProperty, from, to);
    }

    private List<EqlLinkTypeChange> AlterLinkTypeList()
    {
        var changes = new List<EqlLinkTypeChange>();
        do
        {
            switch (Current.Kind)
            {
                case "RENAMETO":
                    _position++;
                    changes.Add(new EqlRenameLinkType(Instance()));
                    break;
                case "MODIFY_DIRECTIONALITY":
                    _position++;
                    var directional = Current.Kind switch
                    {
                        "DIRECTIONAL" => true,
                        "NON_DIRECTIONAL" => false,
                        _ => throw Error("DIRECTIONAL", "NON_DIRECTIONAL"),
                    };
                    _position++;
                    changes.Add(new EqlModifyDirectionality(directional));
                    break;
                case "ADDDOMAIN":
                case "DROPDOMAIN":
                case "ADDRANGE":
                case "DROPRANGE":
                    var items = new List<EqlDomainRangeItem>();
                    do
                    {
                        var action = Current.Kind switch
                        {
                            "ADDDOMAIN" => EqlDomainRangeAction.AddDomain,
                            "DROPDOMAIN" => EqlDomainRangeAction.DropDomain,
                            "ADDRANGE" => EqlDomainRangeAction.AddRange,
                            _ => EqlDomainRangeAction.DropRange,
                        };
                        _position++;
                        items.Add(new EqlDomainRangeItem(action, Instance()));
                    }
                    while (Is(",") && Peek().Kind is "ADDDOMAIN" or "DROPDOMAIN" or "ADDRANGE" or "DROPRANGE" && Accept(","));
                    changes.Add(new EqlAmendDomainRange(items));
                    break;
                default:
                    throw Error("RENAMETO", "MODIFY_DIRECTIONALITY", "ADDDOMAIN", "DROPDOMAIN", "ADDRANGE", "DROPRANGE");
            }
        }
        while (Accept(","));
        return changes;
    }

    // ----- entity and link DML -----

    private EqlCreateEntity CreateEntity()
    {
        var name = IdOrUrl();
        Expect("(");
        var attributes = EntityAttributes();
        Expect(")");
        string? parameter = null;
        if (Accept("QUERYAS"))
        {
            parameter = ParameterName();
        }

        return new EqlCreateEntity(name, attributes, parameter);
    }

    private string ParameterName()
    {
        Accept("%");
        return Id();
    }

    private List<EqlAttributeValue> EntityAttributes()
    {
        var attributes = new List<EqlAttributeValue>();
        do
        {
            var name = Attribute();
            attributes.Add(new EqlAttributeValue(name, Value()));
        }
        while (Accept(","));
        return attributes;
    }

    private List<EqlAttributeValue> UpdateEntityDefinition()
    {
        Expect("SET");
        Expect("(");
        var attributes = EntityAttributes();
        Expect(")");
        return attributes;
    }

    private (string From, string To) LinkEnds()
    {
        Expect("LINKFROM");
        var from = Instance();
        Expect(",");
        Expect("LINKTO");
        var to = Instance();
        return (from, to);
    }

    private EqlUpdateLink UpdateLink()
    {
        var name = IdOrUrl();
        var (from, to) = LinkEnds();
        Expect(",");
        Expect("NEW_LINKFROM");
        var newFrom = Instance();
        Expect(",");
        Expect("NEW_LINKTO");
        var newTo = Instance();
        Expect(",");
        Expect("NEW_LINKNAME");
        var newName = Instance();
        return new EqlUpdateLink(name, from, to, newFrom, newTo, newName);
    }

    // ----- queries -----

    private EqlSearch ParseQueries()
    {
        var queries = new List<EqlQuery>();
        while (true)
        {
            var network = Peek().Kind == "NETWORK";
            EqlQuery query = network ? NetworkQuery() : Query();
            if (Accept("QUERYAS"))
            {
                query = query with { QueryAs = ParameterName() };
            }

            queries.Add(query);
            if (Is(",") && Peek().Kind == "SELECT")
            {
                _position++;
                continue;
            }

            return new EqlSearch(queries);
        }
    }

    private EqlTabularQuery Query()
    {
        Expect("SELECT");
        var selectAll = Accept("*");
        var attributes = new List<EqlSelectedColumn>();
        if (!selectAll)
        {
            do
            {
                attributes.Add(SelectAttribute());
            }
            while (Is(",") && Peek().Kind != "SELECT" && Accept(","));
        }

        Expect("FROM");
        var from = Is("URL") ? Expect("URL").Text : Id();
        return new EqlTabularQuery(attributes, selectAll, from, Selection(), null);
    }

    private EqlSelectedColumn SelectAttribute()
    {
        var first = Id();
        if (Accept("@"))
        {
            var alias = Id();
            Expect(".");
            return new EqlSelectedColumn(Id(), alias, first);
        }

        if (Accept("."))
        {
            return new EqlSelectedColumn(Id(), first, null);
        }

        return new EqlSelectedColumn(first, null, null);
    }

    private EqlNetworkQuery NetworkQuery()
    {
        Expect("SELECT");
        Expect("NETWORK");
        Expect("IN");
        var url = Expect("URL").Text;
        Expect("FROM");
        var entities = new List<EqlNetworkEntity>();
        void Entity()
        {
            var type = IdOrUrl();
            entities.Add(new EqlNetworkEntity(type, Is("ID") ? Id() : null));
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

        return new EqlNetworkQuery(url, entities, Selection(), null);
    }

    /// <summary>An optional <c>WHERE</c> part: filters, then network links.</summary>
    private EqlWhere? Selection()
    {
        if (!Accept("WHERE"))
        {
            return null;
        }

        var filters = new List<EqlFilter>();
        var all = Accept("*");
        if (!all)
        {
            do
            {
                filters.Add(Filter());
            }
            while (Is(",") && Peek().Kind != "SELECT" && Accept(","));
        }

        var links = new List<EqlNetworkLink>();
        while (Is("LINKFROM"))
        {
            links.Add(NetworkLink());
            if (!Accept("AND"))
            {
                break;
            }
        }

        return new EqlWhere(all, filters, links);
    }

    private EqlNetworkLink NetworkLink()
    {
        Expect("LINKFROM");
        var kind = Current.Kind switch
        {
            "DIRECTIONAL_LINK" => EqlLinkKind.Directional,
            "NON_DIRECTIONAL_LINK" => EqlLinkKind.NonDirectional,
            "ELASTIC_LINK" => EqlLinkKind.Elastic,
            _ => throw Error("DIRECTIONAL_LINK", "NON_DIRECTIONAL_LINK", "ELASTIC_LINK"),
        };

        _position++;
        var from = Id();
        Expect("TO");
        var to = Id();
        if (kind == EqlLinkKind.Elastic)
        {
            Expect("WITHIN");
            var hops = Expect("INT32").Text;
            Expect("HOPS");
            return new EqlNetworkLink(kind, from, to, null, hops);
        }

        Expect("=");
        return new EqlNetworkLink(kind, from, to, Id(), null);
    }

    private EqlFilter Filter()
    {
        string? alias = null;
        if (Is("ID") && Peek().Kind == ".")
        {
            alias = Id();
            Expect(".");
        }

        var name = Attribute();
        if (Accept("BETWEEN"))
        {
            var low = Value();
            Expect("AND");
            var high = Value();
            return new EqlFilter(alias, name, EqlOperator.Between, false, [low, high]);
        }

        if (Is("IN") || (Is("NOT") && Peek().Kind is "IN" or "NOT"))
        {
            var negated = false;
            while (Accept("NOT"))
            {
                negated = true;
            }

            Expect("IN");
            Expect("(");
            var values = new List<string>();
            do
            {
                values.Add(Value());
            }
            while (Accept(","));
            Expect(")");
            return new EqlFilter(alias, name, EqlOperator.In, negated, values);
        }

        var not = Accept("NOT");
        var op = Current.Kind switch
        {
            "=" => EqlOperator.Equality,
            ">" => EqlOperator.GreaterThan,
            "<" => EqlOperator.LessThan,
            "LIKE" => EqlOperator.Like,
            "SOUNDSLIKE" => EqlOperator.SoundsLike,
            _ => throw Error("=", ">", "<", "LIKE", "SOUNDSLIKE", "BETWEEN", "IN", "NOT"),
        };
        _position++;
        return new EqlFilter(alias, name, op, not, [Value()]);
    }
}
