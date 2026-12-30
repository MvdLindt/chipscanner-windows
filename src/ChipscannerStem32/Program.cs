using System.Speech.Synthesis;

// Kleine 32-bits helper: alleen zo kan Chipscanner (64-bit) ook
// SAPI5-stemmen gebruiken die alleen als 32-bit zijn geïnstalleerd,
// bijvoorbeeld sommige Classic Voices- en Vocalizer-stemmen.
if (args.Length > 0 && args[0] == "list")
{
    using var synth = new SpeechSynthesizer();
    foreach (var voice in synth.GetInstalledVoices().Where(v => v.Enabled))
    {
        var info = voice.VoiceInfo;
        Console.WriteLine(info.Name + "\t" + info.Culture.Name + "\t" + info.Gender);
    }
    return 0;
}
if (args.Length > 0 && args[0] == "speak")
{
    var voiceName = Console.ReadLine() ?? "";
    var text = Console.In.ReadToEnd();
    using var synth = new SpeechSynthesizer();
    if (voiceName.Length > 0) synth.SelectVoice(voiceName);
    synth.Speak(text);
    return 0;
}
return 1;
