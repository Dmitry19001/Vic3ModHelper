using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Vic3ModManager.Windows;

public enum DialogChoice
{
    Cancel,
    Confirm,
    Save,
    Discard,
    Convert,
    ConvertDontAsk,
    SkipConversion
}

public sealed record DialogOption(string Label, DialogChoice Choice, bool Primary = false);

public partial class CustomMessageBox : Window
{
    public CustomMessageBox() => InitializeComponent();

    public CustomMessageBox(string title, string message, params DialogOption[] options) : this()
    {
        Title = title;
        MessageText.Text = message;

        foreach (DialogOption option in options)
        {
            var button = new Button { Content = option.Label, Margin = new Thickness(5, 0, 0, 0) };
            if (option.Primary)
            {
                button.Classes.Add("primary");
                button.IsDefault = true;
            }
            button.Click += (_, _) => Close(option.Choice);
            Buttons.Children.Add(button);
        }
    }

    public static Task<DialogChoice> ShowAsync(Window owner, string title, string message, params DialogOption[] options)
    {
        return new CustomMessageBox(title, message, options).ShowDialog<DialogChoice>(owner);
    }

    public static Task<DialogChoice> ShowConversionAsync(Window owner, int tracksToConvert)
    {
        return ShowAsync(owner, Tr("ConvertMusic"), Tr("ConversionQuestion", tracksToConvert),
            new DialogOption(Tr("Convert"), DialogChoice.Convert, true),
            new DialogOption(Tr("ConvertAlways"), DialogChoice.ConvertDontAsk),
            new DialogOption(Tr("SkipConversion"), DialogChoice.SkipConversion),
            new DialogOption(Tr("CancelExport"), DialogChoice.Cancel));
    }

    private void Dialog_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close(DialogChoice.Cancel);
    }
}
