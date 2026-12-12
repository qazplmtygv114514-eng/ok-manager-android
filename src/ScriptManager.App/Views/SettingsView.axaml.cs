using Avalonia.Controls;
using ScriptManager.App.ViewModels;
using ScriptManager.Core.Localization;

namespace ScriptManager.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is SettingsViewModel vm)
            {
                vm.AlertHandler = AlertAsync;
            }
        };
    }

    private async Task AlertAsync(string title, string message)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        await new ConfirmWindow(title, message, Loc.Get("Common_Ok"), showCancel: false).ShowDialog<bool>(owner);
    }
}
