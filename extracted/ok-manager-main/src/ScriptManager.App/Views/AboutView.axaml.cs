using Avalonia.Controls;
using ScriptManager.App.ViewModels;

namespace ScriptManager.App.Views;

public partial class AboutView : UserControl
{
    public AboutView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is AboutViewModel vm)
            {
                vm.ConfirmHandler = ConfirmAsync;
            }
        };
    }

    private async Task<bool> ConfirmAsync(string title, string message, string confirmText)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return false;
        return await new ConfirmWindow(title, message, confirmText).ShowDialog<bool>(owner);
    }
}
