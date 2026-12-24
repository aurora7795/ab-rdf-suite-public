using System.Text.Json.Serialization;

namespace AbRdfSuite.Ariadne.ChangeSets;

/// <summary>Where a change set stands.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChangeSetStatus>))]
public enum ChangeSetStatus
{
    /// <summary>Staged and waiting for a person to approve or reject it. Nothing has reached the store.</summary>
    Pending,

    /// <summary>Approved and applied to the store.</summary>
    Approved,

    /// <summary>Rejected; it was never applied.</summary>
    Rejected,

    /// <summary>Approved, but the store refused the update; nothing was applied.</summary>
    Failed,
}

/// <summary>What one statement of a change set does.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChangeKind>))]
public enum ChangeKind
{
    /// <summary>CREATE ENTITY.</summary>
    CreateEntity,

    /// <summary>UPDATE ENTITY.</summary>
    UpdateEntity,

    /// <summary>DELETE ENTITY.</summary>
    DeleteEntity,

    /// <summary>CREATE LINK.</summary>
    CreateLink,

    /// <summary>UPDATE LINK.</summary>
    UpdateLink,

    /// <summary>DELETE LINK.</summary>
    DeleteLink,

    /// <summary>CREATE ENTITY_TYPE.</summary>
    CreateEntityType,

    /// <summary>ALTER ENTITY_TYPE.</summary>
    AlterEntityType,

    /// <summary>DELETE ENTITY_TYPE.</summary>
    DeleteEntityType,

    /// <summary>CREATE link type.</summary>
    CreateLinkType,

    /// <summary>ALTER LINK_TYPE.</summary>
    AlterLinkType,

    /// <summary>DELETE LINK_TYPE.</summary>
    DeleteLinkType,
}

/// <summary>One EQL statement of a change set, with the SPARQL Update it produced.</summary>
/// <param name="Eql">The statement.</param>
/// <param name="Kind">What it does.</param>
/// <param name="Result">What Ariadne said when staging it, for example "Entity e1 added" or "1 entity deleted".</param>
/// <param name="Updates">The SPARQL Update operations that applying it sends, in order. Empty when the statement changes nothing.</param>
public sealed record ChangeSetStatement(string Eql, ChangeKind Kind, string Result, IReadOnlyList<string> Updates);

/// <summary>
/// A reviewable set of changes an agent proposed: EQL plus the SPARQL Update it generates. It is applied only when a person approves it.
/// </summary>
/// <param name="Id">The identifier, such as <c>cs-1a2b3c4d</c>.</param>
/// <param name="Title">A short description from the proposer.</param>
/// <param name="Proposer">Who staged it, for example an agent's name.</param>
/// <param name="CreatedAt">When it was staged.</param>
/// <param name="Status">Where it stands.</param>
/// <param name="Statements">The statements, in the order they are applied.</param>
/// <param name="DecidedAt">When it was approved or rejected.</param>
/// <param name="DecidedBy">Who approved or rejected it.</param>
/// <param name="Note">A reason given on rejection, or the error when it failed.</param>
public sealed record ChangeSet(
    string Id,
    string Title,
    string Proposer,
    DateTimeOffset CreatedAt,
    ChangeSetStatus Status,
    IReadOnlyList<ChangeSetStatement> Statements,
    DateTimeOffset? DecidedAt = null,
    string? DecidedBy = null,
    string? Note = null)
{
    /// <summary>Gets every SPARQL Update operation of the set, in order.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Updates => [.. Statements.SelectMany(s => s.Updates)];
}
