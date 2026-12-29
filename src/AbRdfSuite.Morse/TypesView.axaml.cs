using AbRdfSuite.AppCore;
using AbRdfSuite.Ui;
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
        DeleteEntityButton.Click += async (_, _) => await ConfirmThenAsync(m => m.DescribeEntityTypeDeletionAsync(), m => m.DeleteEntityTypeAsync());
        NewLinkButton.Click += (_, _) => Model?.NewLinkType();
        SaveLinkButton.Click += async (_, _) => await Run(m => m.SaveLinkTypeAsync());
        DeleteLinkButton.Click += async (_, _) => await ConfirmThenAsync(m => m.DescribeLinkTypeDeletionAsync(), m => m.DeleteLinkTypeAsync());
        BuildColourRow();
        ActualThemeVariantChanged += (_, _) => PaintColourRow();
        ResetColourButton.Click += (_, _) => ChooseColour(null);
        DataContextChanged += async (_, _) =>
        {
            if (Model is { } model)
            {
                model.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName is nameof(SchemaEditorViewModel.EntityName) or nameof(SchemaEditorViewModel.SelectedEntityType))
                    {
                        PaintPreview();
                    }
                };
                PaintPreview();
                await model.RefreshAsync();
            }
        };
        ActualThemeVariantChanged += (_, _) => PaintPreview();
        SizeChanged += (_, e) => TypePreview.IsVisible = e.NewSize.Width >= PreviewMinimumWidth;
    }

    /// <summary>The page width below which the type preview hides, so the form keeps its room.</summary>
    internal const double PreviewMinimumWidth = 1000;

    private SchemaEditorViewModel? Model => DataContext as SchemaEditorViewModel;

    private async Task Run(Func<SchemaEditorViewModel, Task> action)
    {
        if (Model is { } model)
        {
            await action(model);
        }
    }

    /// <summary>Gets or sets what shows the confirmation; tests set it, because a real modal dialog blocks the test host.</summary>
    internal Func<Window, Task<bool>>? DialogRunner { get; set; }

    private async Task ConfirmThenAsync(Func<SchemaEditorViewModel, Task<string?>> question, Func<SchemaEditorViewModel, Task> delete)
    {
        if (Model is not { } model || await question(model) is not { } text)
        {
            return;
        }

        var dialog = new ConfirmDialog(text, "Delete");
        var confirmed = false;
        if (DialogRunner is { } runner)
        {
            confirmed = await runner(dialog);
        }
        else if (TopLevel.GetTopLevel(this) is Window owner)
        {
            confirmed = await dialog.ShowDialog<bool>(owner);
        }

        if (confirmed)
        {
            await delete(model);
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

    private void BuildColourRow()
    {
        for (var i = 0; i < EntityPalette.Count; i++)
        {
            var hue = i;
            var swatch = new Button { Name = "Colour" + hue, Width = 22, Height = 22, MinHeight = 22, Padding = new Avalonia.Thickness(0), Margin = new Avalonia.Thickness(0, 0, 4, 4) };
            ToolTip.SetTip(swatch, "Use this colour for the selected type");
            swatch.Click += (_, _) => ChooseColour(hue);
            ColourRow.Children.Add(swatch);
        }

        PaintColourRow();
    }

    private void PaintColourRow()
    {
        for (var i = 0; i < ColourRow.Children.Count; i++)
        {
            ((Button)ColourRow.Children[i]).Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse(EntityPalette.Hue(i, CanvasConverters.IsDark)));
        }
    }

    private void ChooseColour(int? hue)
    {
        if (Model?.SelectedEntityType is { } type)
        {
            EntityPalette.Choose(type.Name, hue);
            PaintColourRow();
            PaintPreview();
        }
    }

    /// <summary>Paints the preview box in the colour the type has on the Canvas, in the current theme.</summary>
    private void PaintPreview()
    {
        var colour = CanvasConverters.TypeColour(Model?.EntityName ?? string.Empty);
        PreviewBox.BorderBrush = new Avalonia.Media.SolidColorBrush(colour);
        PreviewBox.Background = CanvasConverters.Fill(colour);
    }
}
