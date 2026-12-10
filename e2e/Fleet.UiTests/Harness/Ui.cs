using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;

namespace Fleet.UiTests.Harness;

// Small helpers over UI Automation: elements are found by the automation ids of the application.
public static class Ui
{
    public static AutomationElement Find(AutomationElement root, string automationId) =>
        root.FindFirstDescendant(cf => cf.ByAutomationId(automationId))
        ?? throw new InvalidOperationException($"The element {automationId} was not found.");

    public static void Focus(Window window, string automationId)
    {
        window.Focus();
        Find(window, automationId).Focus();
    }

    public static void Type(Window window, string automationId, string text)
    {
        Focus(window, automationId);
        Keyboard.Type(text);
    }

    public static void Click(Window window, string automationId) => Find(window, automationId).AsButton().Invoke();

    public static void Press(VirtualKeyShort key) => Keyboard.Type(key);

    public static string? HelpText(AutomationElement element) => element.Properties.HelpText.ValueOrDefault;

    public static string FocusedId(Window window) => window.Automation.FocusedElement()?.AutomationId ?? string.Empty;

    public static bool WaitFor(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(150);
        }

        return condition();
    }
}
