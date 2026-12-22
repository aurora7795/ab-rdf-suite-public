using AbRdfSuite.AppCore;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AbRdfSuite.Morse;

/// <summary>The Types tab: create, change and delete entity types and link types. It only moves data between controls and <see cref="SchemaEditorViewModel"/>.</summary>
public sealed partial class TypesView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="TypesView"/> class.</summary>
    public TypesView()
    {
        InitializeComponent();
        RefreshButton.Click += async (_, _) => await Run(m => m.RefreshAsync());
        ExportTypeButton.Click += async (_, _) => await PickAndExportAsync();
        NewEntityButton.Click += (_, _) => Model?.NewEntityType();
        AddAttributeButton.Click += (_, _) => Model?.AddAttribute();
        SaveEntityButton.Click += async (_, _) => await Run(m => m.SaveEntityTypeAsync());
        DeleteEntityButton.Click += async (_, _) => await Run(m => m.DeleteEntityTypeAsync());
        NewLinkButton.Click += (_, _) => Model?.NewLinkType();
        SaveLinkButton.Click += async (_, _) => await Run(m => m.SaveLinkTypeAsync());
        DeleteLinkButton.Click += async (_, _) => await Run(m => m.DeleteLinkTypeAsync());
        DataContextChanged += async (_, _) =>
        {
            if (Model is { } model)
            {
                await model.RefreshAsync();
            }
        };
    }

    private SchemaEditorViewModel? Model => DataContext as SchemaEditorViewModel;

    private async Task Run(Func<SchemaEditorViewModel, Task> action)
    {
        if (Model is { } model)
        {
            await action(model);
        }
    }

    /// <summary>Writes the selected entity type's data to a file. Tests drive the view with this.</summary>
    /// <param name="path">The file; its extension gives the syntax.</param>
    /// <returns>A task that completes when the file is written.</returns>
    internal async Task ExportTypeDataAsync(string path)
    {
        if (Model is { } model)
        {
            await model.ExportSelectedTypeAsync(path, ExportGraphBox.Text);
        }
    }

    private async Task PickAndExportAsync()
    {
        if (Model?.SelectedEntityType is not { } selected || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage)
        {
            return;
        }

        var file = await storage.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = "Export " + selected.Name + " data",
            SuggestedFileName = selected.Name + ".ttl",
            DefaultExtension = "ttl",
            FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType("Turtle, N-Quads, JSON-LD") { Patterns = [.. RdfFileTransfer.Patterns] }],
        });
        if (file?.Path is { IsFile: true, LocalPath: { } path })
        {
            await ExportTypeDataAsync(path);
        }
    }

    private void OnRemoveAttribute(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: AttributeRow row })
        {
            Model?.RemoveAttribute(row);
        }
    }
}
