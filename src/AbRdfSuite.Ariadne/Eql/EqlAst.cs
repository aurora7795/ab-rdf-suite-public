namespace AbRdfSuite.Ariadne.Eql;

// The syntax tree of one EQL statement (ADR 0009). Names and values are kept as the lexer read them: a quoted value keeps its
// quotes, an IRI is the text between its delimiters, a "%alias.name" value starts with "%". Nothing is resolved against a
// namespace here; that happens when the tree is executed.

/// <summary>One parsed EQL statement.</summary>
public abstract record EqlStatement;

/// <summary><c>BEGIN TRANSACTION IN url</c>.</summary>
/// <param name="Url">The graph or store the transaction is for.</param>
public sealed record EqlBeginTransaction(string Url) : EqlStatement;

/// <summary><c>END TRANSACTION</c>.</summary>
public sealed record EqlEndTransaction : EqlStatement;

/// <summary>An attribute name with a data type, such as <c>name STRING</c>.</summary>
/// <param name="Name">The attribute name, an identifier, <c>UID</c> or IRI.</param>
/// <param name="DataType">The data type as the XML form spells it: <c>string</c>, <c>dateTime</c>, <c>integer</c>, <c>decimal</c>, <c>float</c>, <c>double</c> or <c>boolean</c>.</param>
public sealed record EqlAttributeDefinition(string Name, string DataType);

/// <summary>An attribute name with a value, such as <c>name 'Ada'</c>.</summary>
/// <param name="Name">The attribute name.</param>
/// <param name="Value">The value, with quotes if it was a string.</param>
public sealed record EqlAttributeValue(string Name, string Value);

// ----- entity type DDL -----

/// <summary>Base of the statements that define entity types.</summary>
public abstract record EqlEntityTypeStatement : EqlStatement;

/// <summary><c>CREATE ENTITY_TYPE name [AS SUBCLASSOF parent] (attributes)</c>.</summary>
/// <param name="Name">The entity type, an identifier or IRI.</param>
/// <param name="SubClassOf">The parent entity type, or <see langword="null"/>.</param>
/// <param name="Attributes">The attributes.</param>
public sealed record EqlCreateEntityType(string Name, string? SubClassOf, IReadOnlyList<EqlAttributeDefinition> Attributes) : EqlEntityTypeStatement;

/// <summary><c>ALTER ENTITY_TYPE name change [, change]</c>.</summary>
/// <param name="Name">The entity type.</param>
/// <param name="Changes">The changes, in the order they were written.</param>
public sealed record EqlAlterEntityType(string Name, IReadOnlyList<EqlEntityTypeChange> Changes) : EqlEntityTypeStatement;

/// <summary><c>DELETE ENTITY_TYPE name</c>.</summary>
/// <param name="Name">The entity type.</param>
public sealed record EqlDeleteEntityType(string Name) : EqlEntityTypeStatement;

/// <summary><c>DESCRIBE ENTITY_TYPE name</c>.</summary>
/// <param name="Name">The entity type.</param>
public sealed record EqlDescribeEntityType(string Name) : EqlEntityTypeStatement;

/// <summary><c>DESCRIBE ATTRIBUTE name</c>.</summary>
/// <param name="Name">The attribute, an identifier, value or IRI.</param>
public sealed record EqlDescribeAttributeType(string Name) : EqlEntityTypeStatement;

/// <summary><c>LIST ALL_ENTITY_TYPES</c>.</summary>
public sealed record EqlListEntityTypes : EqlEntityTypeStatement;

/// <summary>One change of an <c>ALTER ENTITY_TYPE</c> statement.</summary>
public abstract record EqlEntityTypeChange;

/// <summary><c>RENAMETO name</c>.</summary>
/// <param name="NewName">The new name.</param>
public sealed record EqlRenameEntityType(string NewName) : EqlEntityTypeChange;

/// <summary><c>ADDATTRIBUTES (attributes)</c>.</summary>
/// <param name="Attributes">The attributes to add.</param>
public sealed record EqlAddAttributes(IReadOnlyList<EqlAttributeDefinition> Attributes) : EqlEntityTypeChange;

/// <summary><c>DROPATTRIBUTES (attributes)</c>.</summary>
/// <param name="Attributes">The attributes to drop.</param>
public sealed record EqlDropAttributes(IReadOnlyList<EqlAttributeDefinition> Attributes) : EqlEntityTypeChange;

/// <summary><c>MODIFYATTRIBUTES (modifications)</c>.</summary>
/// <param name="Modifications">The renames and data type changes.</param>
public sealed record EqlModifyAttributes(IReadOnlyList<EqlAttributeModification> Modifications) : EqlEntityTypeChange;

/// <summary>One attribute modification: a rename or a data type change.</summary>
public abstract record EqlAttributeModification;

/// <summary><c>name RENAMETO newName</c>.</summary>
/// <param name="OldName">The current name.</param>
/// <param name="NewName">The new name.</param>
public sealed record EqlRenameAttributeType(string OldName, string NewName) : EqlAttributeModification;

/// <summary><c>name ATTRIBUTEDATATYPECHANGE type</c>.</summary>
/// <param name="Name">The attribute.</param>
/// <param name="DataType">The new data type, spelled as in <see cref="EqlAttributeDefinition"/>.</param>
public sealed record EqlChangeAttributeDataType(string Name, string DataType) : EqlAttributeModification;

// ----- link type DDL -----

/// <summary>Base of the statements that define link types.</summary>
public abstract record EqlLinkTypeStatement : EqlStatement;

/// <summary><c>CREATE DIRECTIONAL_LINK_TYPE</c> or <c>CREATE NON_DIRECTIONAL_LINK_TYPE</c>.</summary>
/// <param name="Name">The link type.</param>
/// <param name="Directional">Whether the link type has a direction.</param>
/// <param name="SubPropertyOf">The parent link type, or <see langword="null"/>.</param>
/// <param name="From">The entity type links start at (the domain).</param>
/// <param name="To">The entity type links end at (the range).</param>
public sealed record EqlCreateLinkType(string Name, bool Directional, string? SubPropertyOf, string From, string To) : EqlLinkTypeStatement;

/// <summary><c>ALTER LINK_TYPE name change [, change]</c>.</summary>
/// <param name="Name">The link type.</param>
/// <param name="Changes">The changes, in the order they were written.</param>
public sealed record EqlAlterLinkType(string Name, IReadOnlyList<EqlLinkTypeChange> Changes) : EqlLinkTypeStatement;

/// <summary><c>DELETE LINK_TYPE name</c>.</summary>
/// <param name="Name">The link type.</param>
public sealed record EqlDeleteLinkType(string Name) : EqlLinkTypeStatement;

/// <summary><c>DESCRIBE LINK_TYPE name</c>.</summary>
/// <param name="Name">The link type.</param>
public sealed record EqlDescribeLinkType(string Name) : EqlLinkTypeStatement;

/// <summary><c>LIST ALL_LINK_TYPES</c>.</summary>
public sealed record EqlListLinkTypes : EqlLinkTypeStatement;

/// <summary>One change of an <c>ALTER LINK_TYPE</c> statement.</summary>
public abstract record EqlLinkTypeChange;

/// <summary><c>RENAMETO name</c>.</summary>
/// <param name="NewName">The new name.</param>
public sealed record EqlRenameLinkType(string NewName) : EqlLinkTypeChange;

/// <summary><c>MODIFY_DIRECTIONALITY DIRECTIONAL</c> or <c>NON_DIRECTIONAL</c>.</summary>
/// <param name="Directional">The new direction.</param>
public sealed record EqlModifyDirectionality(bool Directional) : EqlLinkTypeChange;

/// <summary>A run of <c>ADDDOMAIN</c>, <c>DROPDOMAIN</c>, <c>ADDRANGE</c> and <c>DROPRANGE</c> items separated by commas.</summary>
/// <param name="Items">The items, in the order they were written.</param>
public sealed record EqlAmendDomainRange(IReadOnlyList<EqlDomainRangeItem> Items) : EqlLinkTypeChange;

/// <summary>What an <see cref="EqlDomainRangeItem"/> does.</summary>
public enum EqlDomainRangeAction
{
    /// <summary>Adds an entity type to the domain.</summary>
    AddDomain,

    /// <summary>Removes an entity type from the domain.</summary>
    DropDomain,

    /// <summary>Adds an entity type to the range.</summary>
    AddRange,

    /// <summary>Removes an entity type from the range.</summary>
    DropRange,
}

/// <summary>One domain or range amendment.</summary>
/// <param name="Action">What to do.</param>
/// <param name="EntityType">The entity type.</param>
public sealed record EqlDomainRangeItem(EqlDomainRangeAction Action, string EntityType);

// ----- entity and link DML -----

/// <summary>Base of the statements that change entities and links.</summary>
public abstract record EqlManipulationStatement : EqlStatement;

/// <summary><c>CREATE ENTITY type (attributes) [QUERYAS %name]</c>.</summary>
/// <param name="EntityType">The entity type.</param>
/// <param name="Attributes">The attribute values.</param>
/// <param name="QueryAs">The parameter name without its <c>%</c>, or <see langword="null"/>.</param>
public sealed record EqlCreateEntity(string EntityType, IReadOnlyList<EqlAttributeValue> Attributes, string? QueryAs) : EqlManipulationStatement;

/// <summary><c>UPDATE ENTITY type SET (attributes) [WHERE ...]</c>.</summary>
/// <param name="EntityType">The entity type.</param>
/// <param name="Attributes">The new attribute values.</param>
/// <param name="Where">The selection, or <see langword="null"/>.</param>
public sealed record EqlUpdateEntity(string EntityType, IReadOnlyList<EqlAttributeValue> Attributes, EqlWhere? Where) : EqlManipulationStatement;

/// <summary><c>DELETE ENTITY type [WHERE ...]</c>.</summary>
/// <param name="EntityType">The entity type.</param>
/// <param name="Where">The selection, or <see langword="null"/>.</param>
public sealed record EqlDeleteEntity(string EntityType, EqlWhere? Where) : EqlManipulationStatement;

/// <summary><c>CREATE LINK type LINKFROM a, LINKTO b</c>.</summary>
/// <param name="LinkType">The link type.</param>
/// <param name="From">The entity the link starts at: a UID or IRI.</param>
/// <param name="To">The entity the link ends at.</param>
public sealed record EqlCreateLink(string LinkType, string From, string To) : EqlManipulationStatement;

/// <summary><c>DELETE LINK type LINKFROM a, LINKTO b</c>.</summary>
/// <param name="LinkType">The link type.</param>
/// <param name="From">The entity the link starts at.</param>
/// <param name="To">The entity the link ends at.</param>
public sealed record EqlDeleteLink(string LinkType, string From, string To) : EqlManipulationStatement;

/// <summary><c>UPDATE LINK type LINKFROM a, LINKTO b, NEW_LINKFROM c, NEW_LINKTO d, NEW_LINKNAME e</c>.</summary>
/// <param name="LinkType">The link type.</param>
/// <param name="From">The entity the link starts at.</param>
/// <param name="To">The entity the link ends at.</param>
/// <param name="NewFrom">The new start.</param>
/// <param name="NewTo">The new end.</param>
/// <param name="NewName">The new link type.</param>
public sealed record EqlUpdateLink(string LinkType, string From, string To, string NewFrom, string NewTo, string NewName) : EqlManipulationStatement;

// ----- queries -----

/// <summary>One or more <c>SELECT</c> queries chained with commas.</summary>
/// <param name="Queries">The queries, in order.</param>
public sealed record EqlSearch(IReadOnlyList<EqlQuery> Queries) : EqlStatement;

/// <summary>One <c>SELECT</c> query.</summary>
/// <param name="QueryAs">The parameter name without its <c>%</c>, or <see langword="null"/>.</param>
public abstract record EqlQuery(string? QueryAs);

/// <summary><c>SELECT attributes FROM type [WHERE ...]</c>.</summary>
/// <param name="Attributes">The selected attributes; empty for <c>SELECT *</c>.</param>
/// <param name="SelectAll">Whether <c>*</c> was written.</param>
/// <param name="EntityType">The entity type, an identifier or IRI.</param>
/// <param name="Where">The selection, or <see langword="null"/>.</param>
/// <param name="QueryAs">The parameter name without its <c>%</c>, or <see langword="null"/>.</param>
public sealed record EqlTabularQuery(IReadOnlyList<EqlSelectedColumn> Attributes, bool SelectAll, string EntityType, EqlWhere? Where, string? QueryAs) : EqlQuery(QueryAs);

/// <summary>One selected attribute: <c>name</c>, <c>alias.name</c> or <c>namespace@alias.name</c>.</summary>
/// <param name="Name">The attribute name.</param>
/// <param name="Alias">The entity alias, or <see langword="null"/>.</param>
/// <param name="Namespace">The namespace, or <see langword="null"/>.</param>
public sealed record EqlSelectedColumn(string Name, string? Alias, string? Namespace);

/// <summary><c>SELECT NETWORK IN url FROM types [WHERE ...]</c>.</summary>
/// <param name="Namespace">The namespace for names that are not IRIs.</param>
/// <param name="EntityTypes">The entity types, at least two.</param>
/// <param name="Where">The selection, or <see langword="null"/>.</param>
/// <param name="QueryAs">The parameter name without its <c>%</c>, or <see langword="null"/>.</param>
public sealed record EqlNetworkQuery(string Namespace, IReadOnlyList<EqlNetworkEntity> EntityTypes, EqlWhere? Where, string? QueryAs) : EqlQuery(QueryAs);

/// <summary>An entity type in the <c>FROM</c> list of a network search.</summary>
/// <param name="EntityType">The entity type, an identifier or IRI.</param>
/// <param name="Alias">The name that filters and links use, or <see langword="null"/>.</param>
public sealed record EqlNetworkEntity(string EntityType, string? Alias);

/// <summary>A <c>WHERE</c> part: filters, then network links.</summary>
/// <param name="All">Whether <c>WHERE *</c> was written, so there are no filters.</param>
/// <param name="Filters">The filters.</param>
/// <param name="Links">The network links.</param>
public sealed record EqlWhere(bool All, IReadOnlyList<EqlFilter> Filters, IReadOnlyList<EqlNetworkLink> Links);

/// <summary>The comparison of a filter.</summary>
public enum EqlOperator
{
    /// <summary><c>=</c>.</summary>
    Equality,

    /// <summary><c>&gt;</c>.</summary>
    GreaterThan,

    /// <summary><c>&lt;</c>.</summary>
    LessThan,

    /// <summary><c>LIKE</c>.</summary>
    Like,

    /// <summary><c>SOUNDSLIKE</c>. The grammar has it; no search supports it.</summary>
    SoundsLike,

    /// <summary><c>BETWEEN low AND high</c>.</summary>
    Between,

    /// <summary><c>IN (values)</c>.</summary>
    In,
}

/// <summary>One filter of a <c>WHERE</c> part.</summary>
/// <param name="Alias">The entity alias, or <see langword="null"/>.</param>
/// <param name="Attribute">The attribute name.</param>
/// <param name="Operator">The comparison.</param>
/// <param name="Negated">Whether <c>NOT</c> was written.</param>
/// <param name="Values">One value, two for <see cref="EqlOperator.Between"/>, any number for <see cref="EqlOperator.In"/>; each as the lexer read it.</param>
public sealed record EqlFilter(string? Alias, string Attribute, EqlOperator Operator, bool Negated, IReadOnlyList<string> Values);

/// <summary>How a network link relates two aliases.</summary>
public enum EqlLinkKind
{
    /// <summary><c>DIRECTIONAL_LINK</c>.</summary>
    Directional,

    /// <summary><c>NON_DIRECTIONAL_LINK</c>.</summary>
    NonDirectional,

    /// <summary><c>ELASTIC_LINK</c>.</summary>
    Elastic,
}

/// <summary><c>LINKFROM kind a TO b = name</c> or <c>LINKFROM ELASTIC_LINK a TO b WITHIN n HOPS</c>.</summary>
/// <param name="Kind">What kind of link.</param>
/// <param name="From">The alias the link starts at.</param>
/// <param name="To">The alias it ends at.</param>
/// <param name="LinkName">The link type of a fixed link, or <see langword="null"/> for an elastic one.</param>
/// <param name="MaxHops">The longest chain of an elastic link as written, or <see langword="null"/> for a fixed one.</param>
public sealed record EqlNetworkLink(EqlLinkKind Kind, string From, string To, string? LinkName, string? MaxHops);
