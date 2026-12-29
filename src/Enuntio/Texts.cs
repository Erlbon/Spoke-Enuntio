// The words Enuntio shows. It speaks English; Roda is told which texts there are and answers with them in the user's language.

using System.Reflection;

namespace Enuntio;

internal static class Texts
{
    internal const string ListeningNorwegian = "Listening · Norwegian";
    internal const string ListeningEnglish = "Listening · English";
    internal const string Writing = "Writing…";
    internal const string GettingTheVoice = "Getting the voice ready";
    internal const string HoldIt = "Hold Win+H for as long as you speak";
    internal const string NothingHeard = "Nothing was heard. Is the right microphone chosen in Windows' sound settings, and may programs use it?";
    internal const string NoMicrophone = "Windows found no microphone";
    internal const string MicrophoneFailed = "The microphone could not be opened";
    internal const string NoLoudspeaker = "The loudspeaker could not be opened";
    internal const string OnTheClipboard = "The words could not be written there. They are on the clipboard";
    internal const string CouldNotWrite = "The speech could not be turned into words";
    internal const string CouldNotRead = "The text could not be read aloud";
    internal const string NothingMarked = "No text is marked";
    internal const string CaptionsNorwegian = "Captions · Norwegian";
    internal const string CaptionsEnglish = "Captions · English";
    internal const string CaptionsOff = "Turn captions off";
    internal const string CannotHear = "Windows does not let Enuntio hear what the PC plays";
    internal const string CaptionsStopped = "The captions stopped";

    /// <summary>Every text above, in English.</summary>
    public static readonly IReadOnlyList<string> All = typeof(Texts)
        .GetFields(BindingFlags.Static | BindingFlags.NonPublic).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToList();

    /// <summary>The texts in the user's language, by their English; one that is missing stays English.</summary>
    public static IReadOnlyDictionary<string, string> Shown { get; set; } = new Dictionary<string, string>();

    public static string Of(string english) => Shown.GetValueOrDefault(english, english);
}
