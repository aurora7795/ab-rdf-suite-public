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
        NewEntityButton.Click += (_, _) => Model?.NewEntityType();
        AddAttributeButton.Click += (_, _) => Model?.AddAttribute();
        SaveEntityButton.Click += async (_, _) => await Run(m => m.SaveEntityTypeAsync());
        DeleteEntityButton.Click += async (_, _) => await Run(m => m.DeleteEntityTypeAsync());
        NewLinkButton.Click += (_, _) => Model?.NewLinkType();
        SaveLinkButton.Click += async (_, _) => await Run(m => m.SaveLinkTypeAsync());
        DeleteLinkButton.Click += async (_, _) => await Run(m => m.DeleteLinkTypeAsync());
        BuildColourRow();
        ActualThemeVariantChanged += (_, _) => PaintColourRow();
        ResetColourButton.Click += (_, _) => ChooseColour(null);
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
        }
    }
}
