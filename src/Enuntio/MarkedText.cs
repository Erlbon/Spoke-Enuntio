// The text that is marked in the program in front. Most programs tell it through UI Automation, which touches nothing. For the
// others the copy key is sent, and what was on the clipboard is put back.

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;

namespace Enuntio;

internal static class MarkedText
{
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();

    /// <summary>Empty when nothing is marked. Runs on the window thread, as the clipboard asks.</summary>
    public static async Task<string> Get()
    {
        // a program that is busy can keep this waiting, so it gets one second
        Task<string> told = Task.Run(FromAutomation);
        if (await Task.WhenAny(told, Task.Delay(1000)) == told && told.Result.Trim().Length > 0) return told.Result;
        return await ByCopying();
    }

    private static string FromAutomation()
    {
        try
        {
            return AutomationElement.FocusedElement?.TryGetCurrentPattern(TextPattern.Pattern, out object pattern) == true
                ? string.Join('\n', ((TextPattern)pattern).GetSelection().Select(r => r.GetText(-1))) : "";
        }
        catch (Exception e) when (e is ElementNotAvailableException or InvalidOperationException or COMException or ArgumentException)
        {
            return "";   // the program does not answer well: the copy key is tried
        }
    }

    private static async Task<string> ByCopying()
    {
        await Input.WaitForLetGo();
        DataObject? before = Keep();
        uint was = GetClipboardSequenceNumber();
        Input.PressCopy();
        for (int i = 0; i < 20 && GetClipboardSequenceNumber() == was; i++) await Task.Delay(25);
        if (GetClipboardSequenceNumber() == was) return "";
        await Task.Delay(50);   // some programs write the clipboard in several steps
        try
        {
            string text = Clipboard.GetText();
            if (before != null) Clipboard.SetDataObject(before, true);
            return text;
        }
        catch (COMException) { return ""; }   // another program holds the clipboard
    }

    /// <summary>What is on the clipboard, in a copy of its own; null when there is nothing, or it cannot be read.</summary>
    private static DataObject? Keep()
    {
        try
        {
            if (Clipboard.GetDataObject() is not { } now) return null;
            var copy = new DataObject();
            foreach (string format in now.GetFormats(false))
            {
                try { if (now.GetData(format, false) is { } data) copy.SetData(format, data); }
                catch (Exception e) when (e is COMException or OutOfMemoryException or NotSupportedException) { }   // one format of several
            }
            return copy.GetFormats().Length > 0 ? copy : null;
        }
        catch (COMException) { return null; }
    }
}
