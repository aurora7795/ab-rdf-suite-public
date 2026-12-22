using System.Collections.ObjectModel;
using System.Globalization;

namespace AbRdfSuite.AppCore;

/// <summary>One attribute value in the entity form.</summary>
public sealed class FormField : ObservableObject
{
    private string text;

    /// <summary>Initializes a new instance of the <see cref="FormField"/> class.</summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="dataType">The XSD local name of its data type.</param>
    /// <param name="text">The value now.</param>
    public FormField(string name, string dataType, string text)
    {
        Name = name;
        DataType = dataType;
        this.text = text;
        Original = text;
    }

    /// <summary>Gets the attribute name.</summary>
    public string Name { get; }

    /// <summary>Gets the XSD local name of the data type.</summary>
    public string DataType { get; }

    /// <summary>Gets the value the field started with; empty for a new entity.</summary>
    public string Original { get; }

    /// <summary>Gets or sets the value as the user typed it.</summary>
    public string Text
    {
        get => text;
        set => SetProperty(ref text, value);
    }
}

/// <summary>State of the dialog that creates or edits an entity: one field per attribute of its type, checked against the data type.</summary>
public sealed class EntityFormViewModel : ObservableObject
{
    private string label;

    /// <summary>Initializes a new instance of the <see cref="EntityFormViewModel"/> class.</summary>
    /// <param name="type">The entity type.</param>
    /// <param name="existing">The node being edited, or <see langword="null"/> for a new entity.</param>
    public EntityFormViewModel(EntityTypeInfo type, CanvasNode? existing = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        Type = type;
        Existing = existing;
        label = existing?.Label ?? string.Empty;
        OriginalLabel = label;
        foreach (var attribute in type.Attributes.OrderBy(a => a.Name, StringComparer.Ordinal))
        {
            var value = existing?.Attributes.FirstOrDefault(a => a.Name == attribute.Name).Value ?? string.Empty;
            Fields.Add(new FormField(attribute.Name, attribute.DataType, value));
        }
    }

    /// <summary>Gets the entity type.</summary>
    public EntityTypeInfo Type { get; }

    /// <summary>Gets the node being edited, or <see langword="null"/>.</summary>
    public CanvasNode? Existing { get; }

    /// <summary>Gets the label the entity started with.</summary>
    public string OriginalLabel { get; }

    /// <summary>Gets the dialog title.</summary>
    public string Title => Existing is null ? "New " + Type.Name : "Edit " + Type.Name;

    /// <summary>Gets the fields, one per attribute.</summary>
    public ObservableCollection<FormField> Fields { get; } = [];

    /// <summary>Gets or sets the label shown on the node. Empty means a default from the first value.</summary>
    public string Label
    {
        get => label;
        set => SetProperty(ref label, value);
    }

    /// <summary>Checks every filled-in value against its data type.</summary>
    /// <returns>A sentence naming the first bad value, or <see langword="null"/> when all are fine.</returns>
    public string? Validate()
    {
        foreach (var field in Fields.Where(f => !string.IsNullOrWhiteSpace(f.Text)))
        {
            var text = field.Text.Trim();
            var good = field.DataType switch
            {
                "integer" => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
                "decimal" => decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
                "float" or "double" => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
                "boolean" => text is "true" or "false" or "1" or "0",
                "dateTime" => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                _ => true,
            };
            if (!good)
            {
                return $"{field.Name} must be a {Describe(field.DataType)}.";
            }
        }

        return null;
    }

    private static string Describe(string dataType) => dataType switch
    {
        "integer" => "whole number",
        "decimal" or "float" or "double" => "number with a decimal point, for example 3.5",
        "boolean" => "true or false",
        "dateTime" => "date and time, for example 2026-12-22T10:00:00Z",
        _ => "text",
    };
}
