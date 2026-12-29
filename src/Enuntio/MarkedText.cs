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
    public static async Task<string> Get(CancellationToken stop)
    {
        // a program that is busy can keep this waiting, so it gets one second
        Task<string> told = Task.Run(FromAutomation);
        if (await Task.WhenAny(told, Task.Delay(1000)) == told && told.Result.Trim().Length > 0) return told.Result;
        return await ByCopying(stop);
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

    private static async Task<string> ByCopying(CancellationToken stop)
    {
        await Input.WaitForLetGo();
        stop.ThrowIfCancellationRequested();
        DataObject before = Keep();
        uint was = GetClipboardSequenceNumber();
        Input.PressCopy();
        // a program that answers later than this leaves the marked text on the clipboard
        for (int i = 0; i < 80 && GetClipboardSequenceNumber() == was; i++) await Task.Delay(25);
        if (GetClipboardSequenceNumber() == was) return "";
        await Task.Delay(50);   // some programs write the clipboard in several steps
        try { return Clipboard.GetText(); }
        finally
        {
            if (before.GetFormats().Length > 0) Clipboard.SetDataObject(before, true);
            else Clipboard.Clear();
        }
    }

    /// <summary>What is on the clipboard, in a copy of its own. Throws when it could not be put back, so that nothing is copied over it.</summary>
    private static DataObject Keep()
    {
        var copy = new DataObject();
        if (Clipboard.GetDataObject() is not { } now) return copy;
        string[] formats = now.GetFormats(false);
        foreach (string format in formats)
        {
            try { if (now.GetData(format, false) is { } data) copy.SetData(format, data); }
            catch (Exception) { }   // one format of several; the program that put it there decides what goes wrong
        }
        // files that are in a mail or an archive are made by their program when they are pasted, and cannot be kept
        if (formats.Contains("FileGroupDescriptorW") || (formats.Length > 0 && copy.GetFormats().Length == 0))
            throw new InvalidOperationException("what is on the clipboard could not be kept, so the marked text was not copied");
        return copy;
    }
}
