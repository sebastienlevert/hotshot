using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;

namespace Hotshot.Views;

internal sealed partial class SettingsWindow
{
    private void LocalConfiguration(StackPanel panel)
    {
        Section(panel, "Configuration");
        var path = UiStyles.Description(_app.Paths.SettingsFile);
        AutomationProperties.SetAutomationId(path, "SettingsLocalPath");
        Card(panel, "Settings on this device", new StackPanel { Spacing = 8, Children =
        {
            UiStyles.Description("Settings stay in your user profile and are not synchronized."),
            path,
        } });
    }
}
