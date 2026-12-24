using System.Globalization;
using AbRdfSuite.Ariadne.ChangeSets;
using AbRdfSuite.Ariadne.Connectors;
using AbRdfSuite.Ariadne.Exceptions;

namespace AbRdfSuite.Mcp;

/// <summary>
/// <c>abrdf-mcp changes ...</c>: the person's side of change sets. An agent can only propose; a person lists, reads and then approves or
/// rejects here (or in the review view in Morse), outside the conversation with the agent.
/// </summary>
public static class ChangesCommand
{
    /// <summary>Gets the usage text.</summary>
    public const string Usage = """
        abrdf-mcp changes <verb> --changes <folder> [options]

          list [--status pending|approved|rejected|failed]   the change sets, newest first
          show <id>                                          the EQL and the SPARQL Update of one
          approve <id>                                       apply it to the store (needs --endpoint or --file)
          reject <id> [--note <reason>]                      discard it; the store is not contacted

          --as <name>   who is deciding (default: the operating system user name)
        """;

    /// <summary>Runs a verb.</summary>
    /// <param name="verb">list, show, approve or reject.</param>
    /// <param name="id">The change set identifier for show, approve and reject.</param>
    /// <param name="status">A status filter for list.</param>
    /// <param name="note">A reason for reject.</param>
    /// <param name="service">The service.</param>
    /// <param name="reviewer">Who is deciding.</param>
    /// <param name="output">Where to write the answer.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>0 on success, 1 when the request cannot be done, 2 for a usage error.</returns>
    public static async Task<int> RunAsync(string verb, string? id, string? status, string? note, ChangeSetService service, string reviewer, TextWriter output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(output);
        try
        {
            switch (verb)
            {
                case "list":
                    ChangeSetStatus? filter = null;
                    if (status is not null)
                    {
                        if (!Enum.TryParse<ChangeSetStatus>(status, ignoreCase: true, out var parsed))
                        {
                            output.WriteLine($"Unknown status '{status}'.");
                            return 2;
                        }

                        filter = parsed;
                    }

                    var sets = await service.ListAsync(filter, cancellationToken).ConfigureAwait(false);
                    if (sets.Count == 0)
                    {
                        output.WriteLine("No change sets.");
                    }

                    foreach (var set in sets)
                    {
                        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{set.Id}  {set.Status.ToString().ToLowerInvariant(),-8}  {set.Statements.Count} statement(s), {set.Updates.Count} update(s)  {set.Title}  [{set.Proposer}, {set.CreatedAt:u}]"));
                    }

                    return 0;
                case "show":
                    return await ShowAsync(id, service, output, cancellationToken).ConfigureAwait(false);
                case "approve":
                    var approved = await service.ApproveAsync(Required(id), reviewer, cancellationToken).ConfigureAwait(false);
                    output.WriteLine(approved.Status == ChangeSetStatus.Approved
                        ? $"{approved.Id} approved and applied ({approved.Updates.Count} update(s))."
                        : $"{approved.Id} failed; nothing was applied. The store said: {approved.Note}");
                    return approved.Status == ChangeSetStatus.Approved ? 0 : 1;
                case "reject":
                    var rejected = await service.RejectAsync(Required(id), reviewer, note, cancellationToken).ConfigureAwait(false);
                    output.WriteLine($"{rejected.Id} rejected; the store was not touched.");
                    return 0;
                default:
                    output.WriteLine(Usage);
                    return 2;
            }
        }
        catch (AriadneChangeSetException e)
        {
            output.WriteLine(e.Message);
            return 1;
        }
    }

    private static string Required(string? id) =>
        id is { Length: > 0 } ? id : throw new AriadneChangeSetException("Give the change set identifier, such as cs-1a2b3c4d.");

    private static async Task<int> ShowAsync(string? id, ChangeSetService service, TextWriter output, CancellationToken cancellationToken)
    {
        var set = await service.GetAsync(Required(id), cancellationToken).ConfigureAwait(false) ?? throw new AriadneChangeSetException($"There is no change set '{id}'.");
        output.WriteLine($"{set.Id}  {set.Status.ToString().ToLowerInvariant()}  {set.Title}");
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Proposed by {set.Proposer} at {set.CreatedAt:u}"));
        if (set.DecidedAt is not null)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Decided by {set.DecidedBy} at {set.DecidedAt:u}{(set.Note is null ? string.Empty : ": " + set.Note)}"));
        }

        foreach (var statement in set.Statements)
        {
            output.WriteLine();
            output.WriteLine($"{statement.Kind}: {statement.Eql}");
            output.WriteLine($"  result: {statement.Result}");
            foreach (var update in statement.Updates)
            {
                output.WriteLine($"  {update}");
            }
        }

        return 0;
    }
}
