using System.Drawing.Imaging;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;
using Tesseract;

namespace Chipscanner;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class MainForm : Form
{
    private readonly Label _nameLabel = new();
    private readonly Label _chipLabel = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1500 };
    private readonly SpeechSynthesizer _speech = new();
    private readonly List<string> _lines = new();
    private readonly ToolStripMenuItem _logbookMenu = new("&Logboek");
    private readonly ToolStripMenuItem _passportMenu = new("Dieren&paspoort");
    private readonly ToolStripMenuItem _fullscreenItem = new("Volledig scherm aan/uit (F11)") { CheckOnClick = false };
    private string _pending = "";
    private List<string> _lastDump = new();
    private bool _menuOpen;
    private bool _fullscreen;
    private string _lastAnimal = "";
    private List<(string Name, string Chip)> _animals = LoadAnimals();
    private VoiceChoice _selectedVoice = new("sapi64", "", "");
    private string _schemeName = "Wit op zwart";
    private bool _dyslexiaFont;
    private double _fontScale = 1.0;
    private MenuStrip? _menu;
    private System.Diagnostics.Process? _voiceProcess;
    private int _speakGeneration;

    private sealed record VoiceChoice(string Engine, string Id, string Display);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern bool PlaySound(byte[]? sound, IntPtr module, uint flags);
    private const uint SndAsync = 0x0001;
    private const uint SndMemory = 0x0004;

    public MainForm()
    {
        Text = "Chipscanner versie 1.4.5";
        Width = 900;
        Height = 600;
        WindowState = FormWindowState.Maximized;
        BackColor = Color.Black;
        ForeColor = Color.White;
        KeyPreview = true;
        AccessibleName = "Chipscanner klaar. Scan een chip. Menu met Alt.";

        _nameLabel.Text = "Klaar";
        _nameLabel.Font = new Font(FontFamily.GenericSansSerif, 72, FontStyle.Bold);
        _nameLabel.Dock = DockStyle.Fill;
        _nameLabel.TextAlign = ContentAlignment.MiddleCenter;
        _nameLabel.BackColor = Color.Black;
        _nameLabel.ForeColor = Color.White;
        _nameLabel.AccessibleName = "Resultaat";

        _chipLabel.Text = "";
        _chipLabel.Font = new Font(FontFamily.GenericSansSerif, 36);
        _chipLabel.Dock = DockStyle.Fill;
        _chipLabel.TextAlign = ContentAlignment.MiddleCenter;
        _chipLabel.BackColor = Color.Black;
        _chipLabel.ForeColor = Color.White;
        _chipLabel.AccessibleName = "Chipnummer";

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Black };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        layout.Controls.Add(_nameLabel, 0, 0);
        layout.Controls.Add(_chipLabel, 0, 1);

        var menu = new MenuStrip { BackColor = Color.Black, ForeColor = Color.White };
        _menu = menu;
        menu.Font = new Font(FontFamily.GenericSansSerif, 14);

        var file = new ToolStripMenuItem("&Bestand") { ForeColor = Color.White };
        var openDump = new ToolStripMenuItem("Dump &openen uit tekstbestand...");
        openDump.Click += (_, _) => OpenDump();
        var saveDump = new ToolStripMenuItem("Laatste dump &opslaan als tekstbestand...");
        saveDump.Click += (_, _) => SaveDump();
        var exit = new ToolStripMenuItem("A&fsluiten");
        exit.Click += (_, _) => Close();
        file.DropDownItems.Add(openDump);
        file.DropDownItems.Add(saveDump);
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(exit);
        menu.Items.Add(file);

        _logbookMenu.ForeColor = Color.White;
        _logbookMenu.DropDownOpening += (_, _) => RebuildAnimalMenus();
        menu.Items.Add(_logbookMenu);

        _passportMenu.ForeColor = Color.White;
        _passportMenu.DropDownOpening += (_, _) => RebuildAnimalMenus();
        menu.Items.Add(_passportMenu);

        var view = new ToolStripMenuItem("B&eeld") { ForeColor = Color.White };
        _fullscreenItem.Click += (_, _) => SetFullscreen(!_fullscreen);
        view.DropDownItems.Add(_fullscreenItem);
        menu.Items.Add(view);

        var settings = new ToolStripMenuItem("&Instellingen") { ForeColor = Color.White };
        var chooseVoice = new ToolStripMenuItem("&Stem kiezen...");
        chooseVoice.Click += (_, _) => ChooseVoice();
        var edit = new ToolStripMenuItem("&Dieren bewerken...");
        edit.Click += (_, _) => EditAnimals();
        settings.DropDownItems.Add(chooseVoice);
        settings.DropDownItems.Add(edit);
        settings.DropDownItems.Add(new ToolStripSeparator());
        var backupNow = new ToolStripMenuItem("Nu &backup maken");
        backupNow.Click += (_, _) => MakeBackup(manual: true);
        var backupFolder = new ToolStripMenuItem("Backup&map kiezen...");
        backupFolder.Click += (_, _) => ChooseBackupFolder();
        var restoreBackup = new ToolStripMenuItem("Backup &terugzetten...");
        restoreBackup.Click += (_, _) => RestoreBackup();
        var accessibility = new ToolStripMenuItem("&Toegankelijkheid: kleurenschema en lettertype...");
        accessibility.Click += (_, _) => ChooseAccessibility();
        settings.DropDownItems.Add(accessibility);
        var autostart = new ToolStripMenuItem("Automatisch starten met &Windows")
        {
            CheckOnClick = false,
            Checked = AutostartAan()
        };
        autostart.Click += (_, _) =>
        {
            bool aan = !AutostartAan();
            ZetAutostart(aan);
            autostart.Checked = AutostartAan();
            Speak(autostart.Checked
                ? "Automatisch starten met Windows staat aan. Chipscanner start voortaan vanzelf als je inlogt, handig in een asiel of opvang."
                : "Automatisch starten met Windows staat uit.");
        };
        settings.DropDownItems.Add(autostart);
        settings.DropDownItems.Add(new ToolStripSeparator());
        settings.DropDownItems.Add(backupNow);
        var backupInterval = new ToolStripMenuItem("Backup&interval kiezen...");
        backupInterval.Click += (_, _) => ChooseBackupInterval();
        settings.DropDownItems.Add(backupInterval);
        settings.DropDownItems.Add(backupFolder);
        settings.DropDownItems.Add(restoreBackup);
        menu.Items.Add(settings);

        var help = new ToolStripMenuItem("&Help") { ForeColor = Color.White };
        var manual = new ToolStripMenuItem("&Handleiding (F1)");
        manual.Click += (_, _) => ShowManual();
        var checkUpdates = new ToolStripMenuItem("Controleren op &updates...");
        checkUpdates.Click += async (_, _) => await CheckForUpdatesAsync(manual: true);
        var mailMaker = new ToolStripMenuItem("&Mail de maker...");
        mailMaker.Click += (_, _) => System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(
                "mailto:chipscanner@mvdl.nl?subject=Chipscanner%20versie%20" + CurrentVersion)
            { UseShellExecute = true });
        var about = new ToolStripMenuItem("&Over Chipscanner");
        about.Click += (_, _) => MessageBox.Show(this,
            "Chipscanner versie 1.4.5.\n\n" +
            "Leest het chipnummer van een dier met een chipreader die als toetsenbord werkt " +
            "(dongle, USB of Bluetooth) en toont en spreekt de naam van het dier.\n\n" +
            "Alle gegevens blijven op deze pc, in de map AppData, Chipscanner. " +
            "Er wordt niets naar internet gestuurd, behalve de updatecontrole bij GitHub als je die gebruikt.\n\n" +
            "Gemaakt door Marcel van de Lindt. Het programma is gratis. " +
            "Vragen of tips? Mail naar chipscanner@mvdl.nl. " +
            "Een donatie is welkom, maar niet verplicht; mail mij als je iets wilt geven.",
            "Over Chipscanner", MessageBoxButtons.OK, MessageBoxIcon.Information);
        help.DropDownItems.Add(manual);
        help.DropDownItems.Add(checkUpdates);
        help.DropDownItems.Add(mailMaker);
        help.DropDownItems.Add(about);
        menu.Items.Add(help);

        foreach (ToolStripMenuItem top in menu.Items)
        {
            top.DropDownOpened += (_, _) => _menuOpen = true;
            top.DropDownClosed += (_, _) => _menuOpen = false;
        }
        RebuildAnimalMenus();
        MainMenuStrip = menu;

        Controls.Add(layout);
        Controls.Add(menu);

        KeyDown += OnKeyDown;
        KeyPress += OnKeyPress;
        _timer.Tick += (_, _) => Announce();
        ApplySavedVoice();
        LoadAccessibility();
        ApplyAccessibility();
        if (_animals.Count == 0)
        {
            _chipLabel.Text = "Nog geen dieren ingesteld. Ga naar menu Instellingen, Dieren bewerken.";
            AccessibleName = "Chipscanner klaar. Nog geen dieren ingesteld. Voeg dieren toe via menu Instellingen, Dieren bewerken.";
        }
        Shown += async (_, _) =>
        {
            MaybeAutoBackup();
            await Task.Delay(2000);
            await CheckForUpdatesAsync(manual: false);
        };
    }

    // ---------- Toetsenbord / scanner ----------
    // De chipreader typt cijfers en Enter als een toetsenbord. We vangen die
    // af met Handled en SuppressKeyPress, zodat NVDA zo min mogelijk
    // toetsaanslagen meldt. Alt (menu), F11 en Esc blijven werken.
    // Let op: NVDA-instellingen zelf (bijvoorbeeld "typte tekens uitspreken")
    // kunnen toch nog geluid geven; dat kan dit programma niet uitzetten.
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Alt && !e.Control && (e.KeyCode is >= Keys.F1 and <= Keys.F9 || e.KeyCode == Keys.F11))
        {
            switch (e.KeyCode)
            {
                case Keys.F2:
                    if (_chipLabel.Text.Length == 15) { Clipboard.SetText(_chipLabel.Text); Speak("Chipnummer gekopieerd."); }
                    else Speak("Nog geen chipnummer om te kopieren.");
                    break;
                case Keys.F3: Speak(_nameLabel.Text); break;
                case Keys.F4:
                    Speak(_chipLabel.Text.Length == 15 ? string.Join(" ", _chipLabel.Text.ToCharArray()) : "Nog geen chipnummer.");
                    break;
                case Keys.F5: OpenDump(); break;
                case Keys.F6: SaveDump(); break;
                case Keys.F7: ChooseVoice(); break;
                case Keys.F8: if (_animals.Count > 0) OpenLogbook(_lastAnimal.Length > 0 ? _lastAnimal : _animals[0].Name); else Speak("Nog geen dieren ingesteld."); break;
                case Keys.F9: if (_animals.Count > 0) ViewPassportPages(_lastAnimal.Length > 0 ? _lastAnimal : _animals[0].Name); else Speak("Nog geen dieren ingesteld."); break;
                case Keys.F1: ShowManual(); break;
                case Keys.F11: SetFullscreen(!_fullscreen); break;
            }
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        if (e.KeyCode == Keys.F11)
        {
            SetFullscreen(!_fullscreen);
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        if (e.KeyCode == Keys.Escape && _fullscreen)
        {
            SetFullscreen(false);
            e.Handled = true;
            e.SuppressKeyPress = true;
            return;
        }
        if (_menuOpen || e.Alt || e.Control)
        {
            return;
        }
        int digit = e.KeyCode switch
        {
            >= Keys.D0 and <= Keys.D9 => e.KeyCode - Keys.D0,
            >= Keys.NumPad0 and <= Keys.NumPad9 => e.KeyCode - Keys.NumPad0,
            _ => -1
        };
        if (digit >= 0)
        {
            _pending += (char)('0' + digit);
            e.Handled = true;
            e.SuppressKeyPress = true;
            RestartTimer();
        }
        else if (e.KeyCode == Keys.Enter)
        {
            if (_pending.Length >= 15)
            {
                _lines.Add(_pending[..15]);
            }
            _pending = "";
            e.Handled = true;
            e.SuppressKeyPress = true;
            RestartTimer();
        }
    }

    private void OnKeyPress(object? sender, KeyPressEventArgs e)
    {
        // Alleen afvangen, niet nog een keer tellen: KeyDown heeft het cijfer
        // al verwerkt en onderdrukt normaal gesproken deze KeyPress.
        if (char.IsDigit(e.KeyChar) || e.KeyChar == '\r' || e.KeyChar == '\n')
        {
            e.Handled = true;
        }
    }

    private void RestartTimer()
    {
        _timer.Stop();
        _timer.Start();
    }

    private void Announce()
    {
        _timer.Stop();
        if (_pending.Length >= 15)
        {
            _lines.Add(_pending[..15]);
        }
        _pending = "";
        if (_lines.Count == 0)
        {
            return;
        }
        var dump = new List<string>(_lines);
        _lines.Clear();
        AnnounceDump(dump);
    }

    private void AnnounceDump(List<string> dump)
    {
        _lastDump = new List<string>(dump);
        // Nieuwste scan staat onderaan de dump: laatste bekende chip wint.
        var chip = dump.LastOrDefault(c => _animals.Any(a => a.Chip == c)) ?? dump[^1];
        var match = _animals.FirstOrDefault(a => a.Chip == chip);
        var name = match.Name ?? "Niets gevonden";
        _nameLabel.Text = name;
        _chipLabel.Text = chip;
        AccessibleName = name + ". " + string.Join(" ", chip.ToCharArray());
        if (match.Name != null) _lastAnimal = match.Name;
        Speak(name);
    }

    private void Speak(string text) => SpeakWith(_selectedVoice, text);

    private void StopSpeaking()
    {
        _speakGeneration++;
        try { _speech.SpeakAsyncCancelAll(); } catch { }
        try { PlaySound(null, IntPtr.Zero, 0); } catch { }
        try { if (_voiceProcess is { HasExited: false }) _voiceProcess.Kill(); } catch { }
        _voiceProcess = null;
    }

    private void SpeakWith(VoiceChoice choice, string text)
    {
        StopSpeaking();
        var generation = _speakGeneration;
        try
        {
            switch (choice.Engine)
            {
                case "geen":
                    // Stem staat uit: alleen het scherm toont naam en nummer.
                    break;
                case "onecore":
                    _ = SpeakOneCoreAsync(choice.Id, text, generation);
                    break;
                case "sapi32":
                    _voiceProcess = StartHelper("ChipscannerStem32.exe", "speak", choice.Id + "\n" + text);
                    break;
                case "espeak":
                    var exe = FindEspeak();
                    if (exe == null) throw new InvalidOperationException("eSpeak NG niet gevonden");
                    _voiceProcess = StartHelper(exe, "-v", text, choice.Id);
                    break;
                default:
                    if (choice.Id.Length > 0)
                    {
                        try { _speech.SelectVoice(choice.Id); } catch { }
                    }
                    _speech.SpeakAsync(text);
                    break;
            }
        }
        catch
        {
            // Valt een stem weg, dan in elk geval de naam nog horen via SAPI5.
            try { _speech.SpeakAsync(text); } catch { }
        }
    }

    private System.Diagnostics.Process StartHelper(string exe, string arg, string stdinText, string? extraArg = null)
    {
        var start = new System.Diagnostics.ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true
        };
        start.ArgumentList.Add(arg);
        if (extraArg != null) start.ArgumentList.Add(extraArg);
        if (arg == "-v") start.ArgumentList.Add("--stdin");
        var process = System.Diagnostics.Process.Start(start)
            ?? throw new InvalidOperationException("Helper kon niet starten");
        process.StandardInput.Write(stdinText);
        process.StandardInput.Close();
        return process;
    }

    private async Task SpeakOneCoreAsync(string voiceId, string text, int generation)
    {
        try
        {
            using var synth = new Windows.Media.SpeechSynthesis.SpeechSynthesizer();
            var voice = Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices
                .FirstOrDefault(v => v.Id == voiceId);
            if (voice != null) synth.Voice = voice;
            using var stream = await synth.SynthesizeTextToStreamAsync(text);
            using var reader = new Windows.Storage.Streams.DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            var bytes = new byte[stream.Size];
            reader.ReadBytes(bytes);
            if (generation == _speakGeneration)
            {
                PlaySound(bytes, IntPtr.Zero, SndAsync | SndMemory);
            }
        }
        catch
        {
            if (generation == _speakGeneration)
            {
                try { _speech.SpeakAsync(text); } catch { }
            }
        }
    }

    private static string? FindEspeak()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "eSpeak NG", "espeak-ng.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "eSpeak NG", "espeak-ng.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "eSpeak", "command_line", "espeak.exe")
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    private List<VoiceChoice> AllVoices()
    {
        var result = new List<VoiceChoice>();
        var sapi64Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var voice in _speech.GetInstalledVoices().Where(v => v.Enabled))
            {
                var info = voice.VoiceInfo;
                if (info.Name.Contains("Online", StringComparison.OrdinalIgnoreCase)) continue;
                sapi64Names.Add(info.Name);
                result.Add(new VoiceChoice("sapi64", info.Name,
                    "SAPI5 64-bit: " + info.Name + " (" + info.Culture.Name + ", " + info.Gender + ")"));
            }
        }
        catch { }
        // SAPI5 32-bit via de helper; alleen stemmen die niet al als 64-bit bestaan.
        try
        {
            var helper = Path.Combine(AppContext.BaseDirectory, "ChipscannerStem32.exe");
            if (File.Exists(helper))
            {
                var start = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = helper, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true
                };
                start.ArgumentList.Add("list");
                using var process = System.Diagnostics.Process.Start(start);
                if (process != null)
                {
                    var output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit(10000);
                    foreach (var line in output.Split('\n'))
                    {
                        var parts = line.Trim().Split('\t');
                        if (parts.Length < 3 || sapi64Names.Contains(parts[0])) continue;
                        if (parts[0].Contains("Online", StringComparison.OrdinalIgnoreCase)) continue;
                        result.Add(new VoiceChoice("sapi32", parts[0],
                            "SAPI5 32-bit: " + parts[0] + " (" + parts[1] + ", " + parts[2] + ")"));
                    }
                }
            }
        }
        catch { }
        // Windows OneCore-stemmen, inclusief de Online-stemmen die via SAPI5 stil blijven.
        try
        {
            foreach (var voice in Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices)
            {
                result.Add(new VoiceChoice("onecore", voice.Id,
                    "Windows OneCore: " + voice.DisplayName + " (" + voice.Language + ", " + voice.Gender + ")"));
            }
        }
        catch { }
        // eSpeak NG, alleen als het los is geïnstalleerd (niet alleen in NVDA).
        try
        {
            var exe = FindEspeak();
            if (exe != null)
            {
                var start = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exe, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true
                };
                start.ArgumentList.Add("--voices");
                using var process = System.Diagnostics.Process.Start(start);
                if (process != null)
                {
                    var output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit(10000);
                    foreach (var line in output.Split('\n').Skip(1))
                    {
                        var match = Regex.Match(line, @"^\s*\d+\s+(\S+)\s+\S+\s+(.+?)\s{2,}(\S+)\s*$");
                        if (!match.Success) continue;
                        result.Add(new VoiceChoice("espeak", match.Groups[3].Value,
                            "eSpeak NG: " + match.Groups[2].Value.Trim() + " (" + match.Groups[1].Value + ")"));
                    }
                }
            }
        }
        catch { }
        return result;
    }

    // ---------- Volledig scherm ----------
    private void SetFullscreen(bool on)
    {
        _fullscreen = on;
        _fullscreenItem.Checked = on;
        WindowState = FormWindowState.Normal;
        FormBorderStyle = on ? FormBorderStyle.None : FormBorderStyle.Sizable;
        WindowState = FormWindowState.Maximized;
        Speak(on ? "Volledig scherm aan. Uit met F11 of Escape." : "Volledig scherm uit.");
    }

    // ---------- Bestand: dump openen en opslaan ----------
    private void OpenDump()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Dump openen uit tekstbestand",
            Filter = "Tekstbestanden (*.txt)|*.txt|Alle bestanden (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        try
        {
            var text = File.ReadAllText(dialog.FileName);
            var chips = Regex.Matches(text, @"\d{15}").Select(m => m.Value).ToList();
            if (chips.Count == 0)
            {
                MessageBox.Show(this, "In dit bestand staat geen chipnummer van 15 cijfers.", "Dump openen",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                Speak("Geen chipnummer gevonden in dit bestand.");
                return;
            }
            AnnounceDump(chips);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Het bestand kon niet worden gelezen. " + ex.Message, "Dump openen",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SaveDump()
    {
        if (_lastDump.Count == 0)
        {
            MessageBox.Show(this, "Er is nog geen dump ontvangen. Scan eerst een chip of open een dump.",
                "Dump opslaan", MessageBoxButtons.OK, MessageBoxIcon.Information);
            Speak("Er is nog geen dump ontvangen.");
            return;
        }
        using var dialog = new SaveFileDialog
        {
            Title = "Laatste dump opslaan als tekstbestand",
            Filter = "Tekstbestanden (*.txt)|*.txt|Alle bestanden (*.*)|*.*",
            FileName = "chipscanner-dump-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        try
        {
            File.WriteAllLines(dialog.FileName, _lastDump);
            Speak("Dump opgeslagen, " + _lastDump.Count + " regels.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Opslaan is mislukt. " + ex.Message, "Dump opslaan",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ---------- Stem kiezen ----------
    private void ApplySavedVoice()
    {
        try
        {
            var path = Path.Combine(AppDir(), "stem.txt");
            if (File.Exists(path))
            {
                var saved = File.ReadAllText(path).Trim();
                var split = saved.IndexOf('|');
                if (split > 0)
                {
                    _selectedVoice = new VoiceChoice(saved[..split], saved[(split + 1)..], "");
                    if (_selectedVoice.Engine == "sapi64")
                    {
                        try { _speech.SelectVoice(_selectedVoice.Id); } catch { }
                    }
                    return;
                }
                if (saved.Length > 0)
                {
                    // Oud formaat: alleen een SAPI5-stemnaam.
                    _selectedVoice = new VoiceChoice("sapi64", saved, "");
                    _speech.SelectVoice(saved);
                    return;
                }
            }
        }
        catch { }
        try
        {
            _speech.SelectVoiceByHints(VoiceGender.NotSet, VoiceAge.NotSet, 0, new System.Globalization.CultureInfo("nl-NL"));
            _selectedVoice = new VoiceChoice("sapi64", _speech.Voice.Name, "");
        }
        catch { }
    }

    private void ChooseVoice()
    {
        var allVoices = AllVoices();
        var engines = new List<(string Id, string Name)>();
        engines.Add(("geen", "Geen stem (alleen scherm)"));
        foreach (var (id, name) in new[]
        {
            ("sapi64", "Microsoft Speech API versie 5 (64 bit)"),
            ("sapi32", "Microsoft Speech API versie 5 (32 bit)"),
            ("onecore", "Windows OneCore stemmen"),
            ("espeak", "eSpeak NG")
        })
        {
            if (allVoices.Any(v => v.Engine == id)) engines.Add((id, name));
        }
        // "Geen stem" kan altijd, ook als er geen enkele stem geinstalleerd is.
        var currentEngine = engines.Any(e => e.Id == _selectedVoice.Engine)
            ? _selectedVoice.Engine : engines[0].Id;
        var currentVoices = new List<VoiceChoice>();

        using var form = new Form { Text = "Stem kiezen", Width = 700, Height = 420, StartPosition = FormStartPosition.CenterParent };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 5 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (var i = 0; i < 5; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var info = new Label
        {
            Dock = DockStyle.Fill, AutoSize = true,
            Text = "Alleen echt geïnstalleerde stemmen. Classic Voices-stemmen staan onder SAPI5 " +
                   "als ze met de Windows-app van Classic Voices zijn geïnstalleerd.",
            AccessibleName = "Uitleg over stemmen"
        };
        layout.Controls.Add(info, 0, 0);
        layout.SetColumnSpan(info, 3);

        var synthLabel = new Label { Text = "Synthesizer:", AutoSize = true, Anchor = AnchorStyles.Left };
        var synthName = new TextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, AccessibleName = "Synthesizer"
        };
        var change = new Button { Text = "Wijzigen...", AutoSize = true, Height = 36, AccessibleName = "Synthesizer wijzigen" };
        layout.Controls.Add(synthLabel, 0, 1);
        layout.Controls.Add(synthName, 1, 1);
        layout.Controls.Add(change, 2, 1);

        var voiceLabel = new Label { Text = "Stem:", AutoSize = true, Anchor = AnchorStyles.Left };
        var voiceBox = new ComboBox
        {
            Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Stem", MaxDropDownItems = 20
        };
        layout.Controls.Add(voiceLabel, 0, 2);
        layout.Controls.Add(voiceBox, 1, 2);
        layout.SetColumnSpan(voiceBox, 2);

        void FillVoices(string engineId)
        {
            currentEngine = engineId;
            synthName.Text = engines.First(e => e.Id == engineId).Name;
            currentVoices = engineId == "geen"
                ? new List<VoiceChoice> { new("geen", "", "Geen stem") }
                : allVoices.Where(v => v.Engine == engineId).ToList();
            voiceBox.Items.Clear();
            foreach (var voice in currentVoices)
            {
                // Alleen de stemnaam tonen, zonder de synthesizer ervoor.
                var display = voice.Display;
                var colon = display.IndexOf(": ", StringComparison.Ordinal);
                voiceBox.Items.Add(colon >= 0 ? display[(colon + 2)..] : display);
                if (voice.Engine == _selectedVoice.Engine && voice.Id == _selectedVoice.Id)
                {
                    voiceBox.SelectedIndex = voiceBox.Items.Count - 1;
                }
            }
            if (voiceBox.SelectedIndex < 0 && voiceBox.Items.Count > 0) voiceBox.SelectedIndex = 0;
        }
        FillVoices(currentEngine);

        change.Click += (_, _) =>
        {
            using var dialog = new Form { Text = "Synthesizer selecteren", Width = 560, Height = 340, StartPosition = FormStartPosition.CenterParent };
            var dialogLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            dialogLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            dialogLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var list = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Synthesizers" };
            foreach (var engine in engines)
            {
                list.Items.Add(engine.Name);
                if (engine.Id == currentEngine) list.SelectedIndex = list.Items.Count - 1;
            }
            if (list.SelectedIndex < 0) list.SelectedIndex = 0;
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            var ok = new Button { Text = "OK", AutoSize = true, Height = 40, DialogResult = DialogResult.OK };
            var cancelDialog = new Button { Text = "Annuleren", AutoSize = true, Height = 40, DialogResult = DialogResult.Cancel };
            list.DoubleClick += (_, _) => { dialog.DialogResult = DialogResult.OK; dialog.Close(); };
            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancelDialog);
            dialogLayout.Controls.Add(list, 0, 0);
            dialogLayout.Controls.Add(buttons, 0, 1);
            dialog.Controls.Add(dialogLayout);
            dialog.AcceptButton = ok;
            dialog.CancelButton = cancelDialog;
            dialog.ActiveControl = list;
            if (dialog.ShowDialog(form) == DialogResult.OK && list.SelectedIndex >= 0)
            {
                FillVoices(engines[list.SelectedIndex].Id);
                voiceBox.Focus();
            }
        };

        var buttonsRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var test = new Button { Text = "Testzin uitspreken", AutoSize = true, Height = 44 };
        var save = new Button { Text = "Opslaan en sluiten", AutoSize = true, Height = 44 };
        var download = new Button { Text = "Meer stemmen installeren...", AutoSize = true, Height = 44 };
        download.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:speech") { UseShellExecute = true }); }
            catch { }
            MessageBox.Show(form, "Windows-instellingen voor spraak is geopend. Kies daar bij Stemmen beheren of Stemmen toevoegen een stem en installeer die. Start Chipscanner daarna opnieuw, dan staat de nieuwe stem in deze lijst.", "Stemmen installeren", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        var cancel = new Button { Text = "Annuleren", AutoSize = true, Height = 44, DialogResult = DialogResult.Cancel };
        test.Click += (_, _) =>
        {
            if (voiceBox.SelectedIndex < 0) return;
            if (currentVoices[voiceBox.SelectedIndex].Engine == "geen")
            {
                MessageBox.Show(form, "De stem staat uit. Naam en chipnummer komen alleen groot op het scherm. " +
                    "Handig als je geen geluid wilt, of als iemand anders meekijkt.",
                    "Stem kiezen", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            SpeakWith(currentVoices[voiceBox.SelectedIndex],
                "Hallo, dit is een testzin. Het dier is klaar om te scannen.");
        };
        save.Click += (_, _) =>
        {
            if (voiceBox.SelectedIndex < 0) return;
            var choice = currentVoices[voiceBox.SelectedIndex];
            try
            {
                _selectedVoice = choice;
                File.WriteAllText(Path.Combine(AppDir(), "stem.txt"), choice.Engine + "|" + choice.Id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(form, "De stem kon niet worden bewaard. " + ex.Message, "Stem kiezen",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            form.Close();
            if (choice.Engine == "geen")
                MessageBox.Show(this, "Stem uitgeschakeld en bewaard. Naam en chipnummer komen alleen op het scherm.",
                    "Stem kiezen", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else
                Speak("Stem gekozen en bewaard. " + voiceBox.Text);
        };
        buttonsRow.Controls.Add(test);
        buttonsRow.Controls.Add(download);
        buttonsRow.Controls.Add(save);
        buttonsRow.Controls.Add(cancel);
        layout.Controls.Add(buttonsRow, 0, 4);
        layout.SetColumnSpan(buttonsRow, 3);

        form.Controls.Add(layout);
        form.CancelButton = cancel;
        form.ActiveControl = voiceBox;
        form.ShowDialog(this);
    }

    // ---------- Dynamische menu's: logboek en paspoort ----------
    private void RebuildAnimalMenus()
    {
        _logbookMenu.DropDownItems.Clear();
        _passportMenu.DropDownItems.Clear();
        foreach (var animal in _animals)
        {
            var name = animal.Name;
            var logItem = new ToolStripMenuItem(name);
            logItem.Click += (_, _) => OpenLogbook(name);
            _logbookMenu.DropDownItems.Add(logItem);

            var passportItem = new ToolStripMenuItem(name);
            var import = new ToolStripMenuItem("Foto's/scans &importeren...");
            import.Click += (_, _) => ImportPassportPages(name);
            var view = new ToolStripMenuItem("Pagina's &bekijken en lezen...");
            view.Click += (_, _) => ViewPassportPages(name);
            passportItem.DropDownItems.Add(import);
            passportItem.DropDownItems.Add(view);
            _passportMenu.DropDownItems.Add(passportItem);
        }
    }

    // ---------- Logboek per dier ----------
    private static string LogbookPath(string animal) =>
        Path.Combine(AppDir(), "logboek-" + SafeName(animal) + ".txt");

    private void OpenLogbook(string animal)
    {
        var path = LogbookPath(animal);
        using var form = new Form { Text = "Logboek van " + animal, Width = 720, Height = 620, StartPosition = FormStartPosition.CenterParent };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var dateBox = new TextBox { Dock = DockStyle.Fill, Text = DateTime.Today.ToString("dd-MM-yyyy"), AccessibleName = "Datum" };
        var weightBox = new TextBox { Dock = DockStyle.Fill, AccessibleName = "Gewicht in kilo, mag leeg blijven" };
        var noteBox = new TextBox { Dock = DockStyle.Fill, AccessibleName = "Notitie" };
        var existing = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            AccessibleName = "Bestaande logboekregels van " + animal,
            Text = File.Exists(path) ? File.ReadAllText(path) : "Nog geen regels in het logboek van " + animal + "."
        };

        layout.Controls.Add(new Label { Text = "Datum:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        layout.Controls.Add(dateBox, 1, 0);
        layout.Controls.Add(new Label { Text = "Gewicht (kg, mag leeg):", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        layout.Controls.Add(weightBox, 1, 1);
        layout.Controls.Add(new Label { Text = "Notitie:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        layout.Controls.Add(noteBox, 1, 2);
        var existingLabel = new Label { Text = "Bestaande regels:", AutoSize = true };
        layout.Controls.Add(existingLabel, 0, 3);
        layout.SetColumnSpan(existingLabel, 2);
        layout.Controls.Add(existing, 0, 4);
        layout.SetColumnSpan(existing, 2);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var add = new Button { Text = "Regel toevoegen en opslaan", AutoSize = true, Height = 44 };
        var close = new Button { Text = "Sluiten", AutoSize = true, Height = 44, DialogResult = DialogResult.Cancel };
        add.Click += (_, _) =>
        {
            var date = dateBox.Text.Trim();
            if (date.Length == 0) date = DateTime.Today.ToString("dd-MM-yyyy");
            var weight = weightBox.Text.Trim();
            var note = noteBox.Text.Trim();
            var line = date + " | gewicht: " + (weight.Length > 0 ? weight + " kg" : "niet ingevuld") +
                       " | " + (note.Length > 0 ? note : "geen notitie");
            try
            {
                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch (Exception ex)
            {
                MessageBox.Show(form, "Opslaan is mislukt. " + ex.Message, "Logboek",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            existing.Text = File.ReadAllText(path);
            weightBox.Text = "";
            noteBox.Text = "";
            Speak("Regel toegevoegd aan het logboek van " + animal + ".");
            existing.Focus();
        };
        buttons.Controls.Add(add);
        buttons.Controls.Add(close);
        layout.Controls.Add(buttons, 0, 5);
        layout.SetColumnSpan(buttons, 2);
        form.Controls.Add(layout);
        form.CancelButton = close;
        form.ActiveControl = dateBox;
        form.ShowDialog(this);
    }

    // ---------- Dierenpaspoort ----------
    private static string PassportDir(string animal)
    {
        var dir = Path.Combine(AppDir(), "paspoort", SafeName(animal));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff", ".gif" };

    private static List<string> PassportPages(string animal) =>
        Directory.GetFiles(PassportDir(animal))
            .Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private void ImportPassportPages(string animal)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Foto's of scans importeren voor " + animal,
            Multiselect = true,
            Filter = "Afbeeldingen (*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.gif)|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.gif|Alle bestanden (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }
        var dir = PassportDir(animal);
        var next = 1;
        foreach (var existingFile in Directory.GetFiles(dir))
        {
            var match = Regex.Match(Path.GetFileNameWithoutExtension(existingFile), @"^pagina-(\d+)$", RegexOptions.IgnoreCase);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var number) && number >= next)
            {
                next = number + 1;
            }
        }
        var copied = 0;
        try
        {
            foreach (var source in dialog.FileNames)
            {
                // Origineel blijft ongewijzigd staan; we bewaren een kopie.
                var target = Path.Combine(dir, "pagina-" + next.ToString("000") + Path.GetExtension(source).ToLowerInvariant());
                File.Copy(source, target, overwrite: false);
                next++;
                copied++;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Importeren is gestopt door een fout. " + copied + " pagina's waren al gekopieerd. " + ex.Message,
                "Dierenpaspoort", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        Speak(copied + (copied == 1 ? " pagina" : " pagina's") + " geïmporteerd voor " + animal + ".");
        MessageBox.Show(this, copied + " pagina('s) geïmporteerd voor " + animal +
            ". De originele bestanden zijn niet veranderd. Lees de pagina's via Dierenpaspoort, " +
            animal + ", Pagina's bekijken en lezen.", "Dierenpaspoort",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ViewPassportPages(string animal)
    {
        var pages = PassportPages(animal);
        using var form = new Form { Text = "Paspoort van " + animal, Width = 860, Height = 640, StartPosition = FormStartPosition.CenterParent };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var list = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Pagina's van het paspoort van " + animal };
        for (var i = 0; i < pages.Count; i++)
        {
            list.Items.Add("Pagina " + (i + 1) + " - " + Path.GetFileName(pages[i]));
        }
        var text = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            AccessibleName = "OCR-tekst van de gekozen pagina",
            Text = pages.Count == 0
                ? "Er zijn nog geen pagina's geïmporteerd voor " + animal + ". Gebruik eerst Foto's/scans importeren."
                : "Kies links een pagina. Staat er al OCR-tekst bij, dan verschijnt die hier. " +
                  "Anders kies je de knop Pagina lezen met OCR."
        };

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var ocr = new Button { Text = "Pagina lezen met OCR", AutoSize = true, Height = 44, Enabled = pages.Count > 0 };
        var close = new Button { Text = "Sluiten", AutoSize = true, Height = 44, DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(ocr);
        buttons.Controls.Add(close);

        void ShowCached()
        {
            if (list.SelectedIndex < 0) return;
            var txtPath = Path.ChangeExtension(pages[list.SelectedIndex], ".txt");
            text.Text = File.Exists(txtPath)
                ? File.ReadAllText(txtPath)
                : "Voor deze pagina is nog geen OCR-tekst bewaard. Kies de knop Pagina lezen met OCR.";
        }
        list.SelectedIndexChanged += (_, _) => ShowCached();

        ocr.Click += async (_, _) =>
        {
            if (list.SelectedIndex < 0)
            {
                Speak("Kies eerst een pagina in de lijst.");
                list.Focus();
                return;
            }
            var pagePath = pages[list.SelectedIndex];
            ocr.Enabled = false;
            text.Text = "Bezig met OCR, even geduld...";
            Speak("Bezig met OCR.");
            try
            {
                var recognized = await Task.Run(() => RunOcr(pagePath));
                var txtPath = Path.ChangeExtension(pagePath, ".txt");
                File.WriteAllText(txtPath, recognized);
                text.Text = recognized.Length > 0 ? recognized : "OCR vond geen tekst op deze pagina.";
                Speak("OCR klaar. De tekst staat in het tekstveld en is bewaard bij de pagina.");
                text.Focus();
                text.SelectionStart = 0;
            }
            catch (Exception ex)
            {
                text.Text = "OCR is mislukt. " + ex.Message;
                MessageBox.Show(form, "OCR is mislukt. Controleer of de map tessdata met nld.traineddata " +
                    "naast het programma staat. Details: " + ex.Message, "Dierenpaspoort",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                ocr.Enabled = true;
            }
        };

        layout.Controls.Add(list, 0, 0);
        layout.Controls.Add(text, 1, 0);
        layout.Controls.Add(buttons, 0, 1);
        layout.SetColumnSpan(buttons, 2);
        form.Controls.Add(layout);
        form.CancelButton = close;
        if (pages.Count > 0)
        {
            list.SelectedIndex = 0;
        }
        form.ActiveControl = list;
        form.ShowDialog(this);
    }

    // Lokale OCR met Tesseract. Eenvoudige beeldverbetering (grijswaarden en
    // meer contrast) gebeurt alleen in het geheugen; het originele bestand
    // wordt nooit overschreven. Er wordt niets uitgesneden of rechtgezet en
    // de originele opmaak blijft niet behouden: alleen platte tekst.
    private static string RunOcr(string imagePath)
    {
        var dataPath = Path.Combine(AppContext.BaseDirectory, "tessdata");
        if (!File.Exists(Path.Combine(dataPath, "nld.traineddata")))
        {
            throw new FileNotFoundException("Het Nederlandse taalbestand nld.traineddata ontbreekt in de map tessdata naast het programma.");
        }
        using var enhanced = EnhanceForOcr(imagePath);
        using var stream = new MemoryStream();
        enhanced.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        using var engine = new TesseractEngine(dataPath, "nld", EngineMode.Default);
        using var pix = Pix.LoadFromMemory(stream.ToArray());
        using var page = engine.Process(pix);
        return page.GetText().Trim();
    }

    private static Bitmap EnhanceForOcr(string imagePath)
    {
        using var source = new Bitmap(imagePath);
        var bitmap = new Bitmap(source.Width, source.Height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.White);
            graphics.DrawImage(source, 0, 0, source.Width, source.Height);
        }
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
        try
        {
            var bytes = Math.Abs(data.Stride) * bitmap.Height;
            var buffer = new byte[bytes];
            Marshal.Copy(data.Scan0, buffer, 0, bytes);
            for (var i = 0; i + 2 < buffer.Length; i += 3)
            {
                // BGR-volgorde in het geheugen.
                var gray = (int)(0.114 * buffer[i] + 0.587 * buffer[i + 1] + 0.299 * buffer[i + 2]);
                var contrasted = (int)Math.Clamp((gray - 128) * 1.3 + 128, 0, 255);
                buffer[i] = buffer[i + 1] = buffer[i + 2] = (byte)contrasted;
            }
            Marshal.Copy(buffer, 0, data.Scan0, bytes);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return bitmap;
    }

    // ---------- Dieren bewerken en instellingen ----------
    private void EditAnimals()
    {
        using var form = new Form { Text = "Dieren bewerken", Width = 640, Height = 520, StartPosition = FormStartPosition.CenterParent };
        var uitleg = new Label
        {
            Dock = DockStyle.Top, AutoSize = true,
            Text = "Een dier per regel: naam;chipnummer (15 cijfers). Voorbeeld: Bram;hier-het-15-cijferige-chipnummer\r\n" +
                   "Chipnummer onbekend? Scan het dier, druk op F2 om het nummer te kopieren, " +
                   "en plak het hier achter de naam en een puntkomma.",
            AccessibleName = "Uitleg dieren bewerken"
        };
        var box = new TextBox
        {
            Multiline = true,
            Dock = DockStyle.Fill,
            Text = string.Join(Environment.NewLine, _animals.Select(a => a.Name + ";" + a.Chip)),
            AccessibleName = "Dieren, een per regel: naam puntkomma chipnummer"
        };
        var save = new Button { Text = "Opslaan", Dock = DockStyle.Bottom, Height = 44 };
        save.Click += (_, _) =>
        {
            var list = new List<(string, string)>();
            foreach (var line in box.Lines)
            {
                var parts = line.Split(';');
                if (parts.Length == 2 && parts[1].Trim().Length == 15)
                {
                    list.Add((parts[0].Trim(), parts[1].Trim()));
                }
            }
            _animals = list;
            SaveAnimals(list);
            RebuildAnimalMenus();
            _chipLabel.Text = list.Count == 0
                ? "Nog geen dieren ingesteld. Ga naar menu Instellingen, Dieren bewerken."
                : "";
            form.Close();
            Speak(list.Count == 0 ? "Geen dieren bewaard." : list.Count + " dieren bewaard.");
        };
        form.Controls.Add(box);
        form.Controls.Add(uitleg);
        form.Controls.Add(save);
        form.ShowDialog(this);
    }

    private static string AppDir()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Chipscanner");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string SafeName(string name)
    {
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '-');
        }
        return name.Trim();
    }

    private static string SettingsPath() => Path.Combine(AppDir(), "dieren.txt");

    private static List<(string Name, string Chip)> LoadAnimals()
    {
        try
        {
            var path = SettingsPath();
            if (File.Exists(path))
            {
                var list = File.ReadAllLines(path)
                    .Select(l => l.Split(';'))
                    .Where(p => p.Length == 2)
                    .Select(p => (p[0].Trim(), p[1].Trim()))
                    .ToList();
                if (list.Count > 0)
                {
                    return list;
                }
            }
        }
        catch { }
        // Geen ingebouwde dieren: de gebruiker voegt zijn eigen dieren toe
        // via Instellingen, Dieren bewerken. Zo staan er nooit chipnummers
        // van iemand in de broncode.
        return new List<(string, string)>();
    }

    private static void SaveAnimals(List<(string Name, string Chip)> animals)
    {
        try
        {
            File.WriteAllLines(SettingsPath(), animals.Select(a => a.Name + ";" + a.Chip));
        }
        catch { }
    }
    // ---------- Automatisch starten met Windows ----------
    private const string AutostartSleutel = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static bool AutostartAan()
    {
        try
        {
            using var sleutel = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(AutostartSleutel);
            return sleutel?.GetValue("Chipscanner") is string waarde && waarde.Length > 0;
        }
        catch { return false; }
    }

    private static void ZetAutostart(bool aan)
    {
        try
        {
            using var sleutel = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(AutostartSleutel);
            if (aan)
                sleutel.SetValue("Chipscanner", "\"" + Environment.ProcessPath + "\"");
            else
                sleutel.DeleteValue("Chipscanner", throwOnMissingValue: false);
        }
        catch { }
    }

    // ---------- Handleiding ----------
    private void ShowManual()
    {
        const string tekst =
            "HANDLEIDING CHIPSCANNER 1.4.5\r\n" +
            "============================\r\n\r\n" +
            "Wat doet Chipscanner?\r\n" +
            "Chipscanner leest het chipnummer van een dier en toont groot op het scherm welk dier het is. " +
            "Als de stem aan staat, spreekt hij de naam ook hardop uit. Zo kun je bijvoorbeeld twee zwarte " +
            "katten uit elkaar houden, ook als je blind bent. Met de stem uit is het programma ook handig " +
            "voor ziende mensen, bijvoorbeeld in een dierenasiel of bij de dierenarts.\r\n\r\n" +
            "Wat heb je nodig?\r\n" +
            "Een chipreader die het chipnummer als toetsenbordaanslagen naar de pc stuurt, gevolgd door Enter. " +
            "Dat kan via een USB-dongle, een USB-kabel of Bluetooth, als de reader maar in toetsenbordstand staat. " +
            "Zet de cursor in Chipscanner, scan het dier, en de naam verschijnt. Er hoeft niets in een tekstvak.\r\n\r\n" +
            "Dieren toevoegen\r\n" +
            "Ga naar menu Instellingen, Dieren bewerken. Zet een dier per regel: naam;chipnummer, " +
            "bijvoorbeeld Bram;hier-het-15-cijferige-chipnummer. Het chipnummer heeft 15 cijfers.\r\n" +
            "Weet je het nummer niet? Scan het dier. Chipscanner toont dan Niets gevonden en het nummer. " +
            "Druk op F2 om het nummer te kopieren, ga naar Dieren bewerken en plak het achter de naam en een puntkomma. " +
            "Opslaan, en de volgende scan geeft de naam.\r\n\r\n" +
            "Sneltoetsen\r\n" +
            "F1  Deze handleiding\r\n" +
            "F2  Chipnummer kopieren\r\n" +
            "F3  Naam nog een keer uitspreken\r\n" +
            "F4  Chipnummer cijfer voor cijfer uitspreken\r\n" +
            "F5  Dump openen uit tekstbestand\r\n" +
            "F6  Laatste dump opslaan als tekstbestand\r\n" +
            "F7  Stem kiezen, of geen stem\r\n" +
            "F8  Logboek van het laatst gescande dier\r\n" +
            "F9  Dierenpaspoort van het laatst gescande dier\r\n" +
            "F11 Volledig scherm aan of uit\r\n" +
            "F10 is de menubalk van Windows en F12 blijft vrij voor NVDA.\r\n\r\n" +
            "Kleurenschema en lettertype\r\n" +
            "Via menu Instellingen, Toegankelijkheid, kies je een kleurenschema voor het hoofdscherm en de menu's: " +
            "wit op zwart, zwart op wit, geel op zwart, zwart op geel, geel op blauw, blauw op geel, blauw op wit, " +
            "wit op blauw of groen op zwart. Handig bij kleurenblindheid of slechtziendheid. " +
            "Daar kun je ook een dyslexievriendelijk lettertype aanzetten (OpenDyslexic als dat geinstalleerd is, " +
            "anders Comic Sans MS of Verdana) en de letters groter maken. Je ziet meteen een voorbeeld en de keuze " +
            "wordt bewaard.\r\n\r\n" +
            "Stem aan of uit\r\n" +
            "Via menu Instellingen, Stem kiezen, of F7. Kies een geinstalleerde stem van SAPI5, Windows OneCore " +
            "of eSpeak NG, of kies Geen stem. Dan komen naam en nummer alleen groot op het scherm, zonder geluid.\r\n\r\n" +
            "Logboek en paspoort\r\n" +
            "Per dier kun je een logboek bijhouden, bijvoorbeeld voor medicijnen of gewicht, en foto's of scans " +
            "van het dierenpaspoort bewaren en met OCR laten voorlezen. Zie de menu's Logboek en Dierenpaspoort.\r\n\r\n" +
            "Automatisch starten met Windows\r\n" +
            "Via menu Instellingen, Automatisch starten met Windows, zet je aan of uit dat Chipscanner vanzelf " +
            "start als je inlogt op de pc. Handig in een asiel of opvang waar de pc de hele dag aanstaat. " +
            "Bij de installer kun je dit ook meteen aanvinken.\r\n\r\n" +
            "Backup\r\n" +
            "Kies via menu Instellingen, Backupmap kiezen, een map voor backups. Kies je een map in je " +
            "Google Drive-map op de pc, dan gaat de backup vanzelf ook naar de cloud. Chipscanner maakt dan " +
            "automatisch een backup als zipbestand met datum in de naam, en bewaart de laatste tien. " +
            "Hoe vaak dat gebeurt kies je via menu Instellingen, Backupinterval kiezen: elke dag, elke week, " +
            "elke maand, of alleen handmatig. " +
            "Met Nu backup maken doe je het meteen. Terugzetten kan via Backup terugzetten; dat overschrijft " +
            "de huidige dieren, logboeken en paspoorten, dus het programma vraagt eerst om bevestiging.\r\n\r\n" +
            "Updates\r\n" +
            "Bij het starten kijkt Chipscanner hooguit een keer per dag of er een nieuwere versie is op GitHub. " +
            "Is die er, dan krijg je een melding en kun je de downloadpagina openen. Installeren doe je zelf; " +
            "je dieren en gegevens blijven daarbij gewoon staan. Handmatig controleren kan via menu Help, " +
            "Controleren op updates. Zonder internet gebeurt er niets en komt er geen foutmelding.\r\n\r\n" +
            "Privacy\r\n" +
            "Alle gegevens blijven op deze pc, in de map AppData, Chipscanner: dieren en chipnummers, logboeken, " +
            "paspoorten en stemkeuze. Chipscanner stuurt niets naar internet, behalve de updatecontrole bij GitHub. " +
            "Een backup gaat alleen naar de map die je zelf kiest.\r\n\r\n" +
            "Als het niet werkt\r\n" +
            "- Gebeurt er niets bij scannen, controleer dan of de reader verbonden is en in toetsenbordstand staat, " +
            "en of Chipscanner het actieve venster is.\r\n" +
            "- Komt er Niets gevonden, dan is dat chipnummer nog niet aan een dier gekoppeld. Voeg het toe zoals hierboven.\r\n" +
            "- Blijft een stem stil, kies dan een andere stem met F7. Microsoft-stemmen met Online in de naam " +
            "werken alleen via Windows OneCore, niet via SAPI5.\r\n" +
            "- Hoor je toetsaanslagen van NVDA tijdens een dump, zet dan in NVDA het uitspreken van getypte tekens uit.\r\n\r\n" +
            "Maker en contact\r\n" +
            "Chipscanner is gemaakt door Marcel van de Lindt en is gratis. " +
            "Vragen of tips? Mail naar chipscanner@mvdl.nl. " +
            "Een donatie is welkom, maar niet verplicht; mail mij als je iets wilt geven.";
        using var form = new Form
        {
            Text = "Handleiding Chipscanner",
            Width = 820, Height = 640,
            StartPosition = FormStartPosition.CenterParent
        };
        var box = new TextBox
        {
            Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical, Text = tekst,
            Font = new Font("Segoe UI", 12f),
            AccessibleName = "Handleiding"
        };
        var close = new Button { Text = "Sluiten", Dock = DockStyle.Bottom, Height = 44, DialogResult = DialogResult.OK };
        form.Controls.Add(box);
        form.Controls.Add(close);
        form.AcceptButton = close;
        form.CancelButton = close;
        form.ActiveControl = box;
        box.SelectionStart = 0;
        form.ShowDialog(this);
    }

    // ---------- Backup ----------
    private static string BackupSettingsPath() => Path.Combine(AppDir(), "backup.txt");

    // IntervalDays: 1 = elke dag, 7 = elke week, 30 = elke maand,
    // 0 = alleen handmatig met Nu backup maken.
    private (string Folder, DateTime Last, int IntervalDays) LoadBackupSettings()
    {
        try
        {
            if (File.Exists(BackupSettingsPath()))
            {
                var lines = File.ReadAllLines(BackupSettingsPath());
                var folder = lines.Length > 0 ? lines[0].Trim() : "";
                var last = lines.Length > 1 && DateTime.TryParse(lines[1], out var parsed)
                    ? parsed : DateTime.MinValue;
                var interval = lines.Length > 2 && int.TryParse(lines[2], out var days)
                    ? days : 7;
                return (folder, last, interval);
            }
        }
        catch { }
        return ("", DateTime.MinValue, 7);
    }

    private void SaveBackupSettings(string folder, DateTime last, int? intervalDays = null)
    {
        try
        {
            int interval = intervalDays ?? LoadBackupSettings().IntervalDays;
            File.WriteAllLines(BackupSettingsPath(),
                new[] { folder, last.ToString("o"), interval.ToString() });
        }
        catch { }
    }

    private void ChooseBackupInterval()
    {
        var (folder, last, current) = LoadBackupSettings();
        var choices = new[]
        {
            (Days: 1, Text: "Elke dag"),
            (Days: 7, Text: "Elke week"),
            (Days: 30, Text: "Elke maand"),
            (Days: 0, Text: "Alleen handmatig, met Nu backup maken"),
        };
        using var form = new Form
        {
            Text = "Backupinterval kiezen",
            Width = 560, Height = 380,
            StartPosition = FormStartPosition.CenterParent
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var label = new Label
        {
            Text = "Hoe vaak moet Chipscanner automatisch een backup maken?" +
                   (string.IsNullOrWhiteSpace(folder)
                       ? "\r\nLet op: er is nog geen backupmap gekozen. Kies die eerst via Backupmap kiezen."
                       : "\r\nBackupmap: " + folder),
            AutoSize = true
        };
        var list = new ListBox
        {
            Dock = DockStyle.Fill,
            AccessibleName = "Backupinterval",
            Font = new Font("Segoe UI", 13f)
        };
        foreach (var choice in choices)
        {
            list.Items.Add(choice.Text);
            if (choice.Days == current) list.SelectedIndex = list.Items.Count - 1;
        }
        if (list.SelectedIndex < 0) list.SelectedIndex = 1;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var save = new Button { Text = "Opslaan en sluiten", AutoSize = true, Height = 44 };
        var cancel = new Button { Text = "Annuleren", AutoSize = true, Height = 44, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) =>
        {
            int days = choices[Math.Max(0, list.SelectedIndex)].Days;
            SaveBackupSettings(folder, last, days);
            form.Close();
            Speak(days == 0
                ? "Backupinterval bewaard: alleen handmatig."
                : "Backupinterval bewaard: " + choices[list.SelectedIndex].Text.ToLowerInvariant() + ".");
            MaybeAutoBackup();
        };
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        layout.Controls.Add(label, 0, 0);
        layout.Controls.Add(list, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        form.Controls.Add(layout);
        form.CancelButton = cancel;
        form.ActiveControl = list;
        form.ShowDialog(this);
    }

    private void ChooseBackupFolder()
    {
        var (current, _, _) = LoadBackupSettings();
        using var dialog = new FolderBrowserDialog
        {
            Description = "Kies de map voor Chipscanner-backups. " +
                          "Kies een map in je Google Drive-map op de pc als de backup ook naar de cloud moet.",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        if (Directory.Exists(current)) dialog.SelectedPath = current;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        SaveBackupSettings(dialog.SelectedPath, DateTime.MinValue);
        Speak("Backupmap bewaard. Er wordt nu meteen een eerste backup gemaakt.");
        MakeBackup(manual: true);
    }

    private void MaybeAutoBackup()
    {
        var (folder, last, intervalDays) = LoadBackupSettings();
        if (string.IsNullOrWhiteSpace(folder) || intervalDays <= 0) return;
        if (DateTime.Now - last < TimeSpan.FromDays(intervalDays)) return;
        MakeBackup(manual: false);
    }

    private void MakeBackup(bool manual)
    {
        var (folder, _, _) = LoadBackupSettings();
        if (string.IsNullOrWhiteSpace(folder))
        {
            if (manual)
            {
                var answer = MessageBox.Show(this,
                    "Er is nog geen backupmap gekozen.\n\nNu een map kiezen? Kies een map in je Google Drive-map " +
                    "op de pc als de backup ook naar de cloud moet.",
                    "Backup maken", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer == DialogResult.Yes) ChooseBackupFolder();
            }
            return;
        }
        try
        {
            Directory.CreateDirectory(folder);
            var zipPath = Path.Combine(folder,
                "chipscanner-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".zip");
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (var file in Directory.EnumerateFiles(AppDir(), "*", SearchOption.AllDirectories))
                {
                    var name = Path.GetFileName(file);
                    if (name.Equals("backup.txt", StringComparison.OrdinalIgnoreCase)) continue;
                    var entryName = Path.GetRelativePath(AppDir(), file);
                    archive.CreateEntryFromFile(file, entryName, CompressionLevel.Optimal);
                }
            }
            SaveBackupSettings(folder, DateTime.Now);
            // Alleen de laatste tien backups bewaren.
            var old = Directory.EnumerateFiles(folder, "chipscanner-backup-*.zip")
                .OrderByDescending(File.GetLastWriteTime).Skip(10).ToList();
            foreach (var file in old)
            {
                try { File.Delete(file); } catch { }
            }
            if (manual)
            {
                Speak("Backup gemaakt.");
                MessageBox.Show(this, "Backup gemaakt:\n" + zipPath,
                    "Backup maken", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception ex)
        {
            if (manual)
                MessageBox.Show(this, "Backup maken is mislukt. " + ex.Message,
                    "Backup maken", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RestoreBackup()
    {
        var (folder, _, _) = LoadBackupSettings();
        using var dialog = new OpenFileDialog
        {
            Title = "Kies een Chipscanner-backup om terug te zetten",
            Filter = "Chipscanner-backups (chipscanner-backup-*.zip)|chipscanner-backup-*.zip|Zipbestanden (*.zip)|*.zip",
            InitialDirectory = Directory.Exists(folder) ? folder : ""
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var answer = MessageBox.Show(this,
            "Backup terugzetten overschrijft de huidige dieren, logboeken, paspoorten en stemkeuze " +
            "met de inhoud van:\n\n" + dialog.FileName + "\n\nDoorgaan?",
            "Backup terugzetten", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (answer != DialogResult.Yes) return;
        try
        {
            var targetRoot = Path.GetFullPath(AppDir());
            using var archive = ZipFile.OpenRead(dialog.FileName);
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue;
                var target = Path.GetFullPath(Path.Combine(targetRoot, entry.FullName));
                if (!target.StartsWith(targetRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    continue; // Pad buiten de Chipscanner-map overslaan.
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, overwrite: true);
            }
            _animals = LoadAnimals();
            ApplySavedVoice();
            RebuildAnimalMenus();
            Speak("Backup teruggezet. " + _animals.Count + " dieren geladen.");
            MessageBox.Show(this, "Backup teruggezet. " + _animals.Count + " dieren geladen.",
                "Backup terugzetten", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Backup terugzetten is mislukt. " + ex.Message,
                "Backup terugzetten", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ---------- Updates ----------
    private const string CurrentVersion = "1.4.5";
    private const string UpdateRepo = "MvdLindt/chipscanner-windows";

    private async Task CheckForUpdatesAsync(bool manual)
    {
        var stampPath = Path.Combine(AppDir(), "updatecontrole.txt");
        try
        {
            if (!manual && File.Exists(stampPath) &&
                DateTime.Now - File.GetLastWriteTime(stampPath) < TimeSpan.FromDays(1))
                return;
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Chipscanner/" + CurrentVersion);
            var json = await http.GetStringAsync(
                "https://api.github.com/repos/" + UpdateRepo + "/releases/latest");
            File.WriteAllText(stampPath, DateTime.Now.ToString("o"));
            using var doc = JsonDocument.Parse(json);
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            var latestText = tag.TrimStart('v', 'V');
            if (Version.TryParse(latestText, out var latest) &&
                Version.TryParse(CurrentVersion, out var current) && latest > current)
            {
                Speak("Er is een nieuwe versie van Chipscanner: " + latestText);
                var answer = MessageBox.Show(this,
                    "Er is een nieuwe versie van Chipscanner: " + latestText +
                    " (je hebt " + CurrentVersion + ").\n\n" +
                    "De downloadpagina openen? Je dieren en gegevens blijven bij installeren gewoon staan.",
                    "Update beschikbaar", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (answer == DialogResult.Yes)
                    System.Diagnostics.Process.Start(
                        new System.Diagnostics.ProcessStartInfo(
                            "https://mvdl.nl/chipscanner/") { UseShellExecute = true });
            }
            else if (manual)
            {
                MessageBox.Show(this,
                    "Je hebt de nieuwste versie: " + CurrentVersion + ".",
                    "Controleren op updates", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch
        {
            // Zonder internet of zonder openbare versie: stil blijven,
            // behalve als de gebruiker er zelf om vroeg.
            if (manual)
                MessageBox.Show(this,
                    "Controleren is niet gelukt. Er is geen internetverbinding, of er staat nog geen " +
                    "openbare versie op GitHub. Je versie is " + CurrentVersion + ".",
                    "Controleren op updates", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    // ---------- Toegankelijkheid: kleurenschema en lettertype ----------
    private static readonly (string Name, Color Fore, Color Back)[] Schemes =
    {
        ("Wit op zwart", Color.White, Color.Black),
        ("Zwart op wit", Color.Black, Color.White),
        ("Geel op zwart", Color.Yellow, Color.Black),
        ("Zwart op geel", Color.Black, Color.Yellow),
        ("Geel op blauw", Color.Yellow, Color.DarkBlue),
        ("Blauw op geel", Color.DarkBlue, Color.Yellow),
        ("Blauw op wit", Color.DarkBlue, Color.White),
        ("Wit op blauw", Color.White, Color.DarkBlue),
        ("Groen op zwart", Color.Lime, Color.Black),
    };

    private string AccessibilityPath() => Path.Combine(AppDir(), "toegankelijkheid.txt");

    private void LoadAccessibility()
    {
        try
        {
            if (!File.Exists(AccessibilityPath())) return;
            var parts = File.ReadAllText(AccessibilityPath()).Trim().Split('|');
            if (parts.Length > 0 && Schemes.Any(x => x.Name == parts[0])) _schemeName = parts[0];
            if (parts.Length > 1) _dyslexiaFont = parts[1] == "1";
            if (parts.Length > 2 && double.TryParse(parts[2],
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var scale))
                _fontScale = Math.Clamp(scale, 0.8, 1.6);
        }
        catch { }
    }

    private void SaveAccessibility()
    {
        try
        {
            File.WriteAllText(AccessibilityPath(),
                _schemeName + "|" + (_dyslexiaFont ? "1" : "0") + "|" +
                _fontScale.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch { }
    }

    private FontFamily AccessibleFontFamily()
    {
        if (_dyslexiaFont)
        {
            foreach (var name in new[] { "OpenDyslexic", "Comic Sans MS", "Verdana", "Tahoma" })
            {
                try
                {
                    var family = new FontFamily(name);
                    if (family.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return family;
                }
                catch { }
            }
        }
        return FontFamily.GenericSansSerif;
    }

    private void ApplyAccessibility()
    {
        var scheme = Schemes.FirstOrDefault(x => x.Name == _schemeName);
        if (scheme.Name == null) scheme = Schemes[0];
        BackColor = scheme.Back;
        ForeColor = scheme.Fore;
        var family = AccessibleFontFamily();
        _nameLabel.Font = new Font(family, (float)(72 * _fontScale), FontStyle.Bold);
        _chipLabel.Font = new Font(family, (float)(36 * _fontScale));
        _nameLabel.BackColor = scheme.Back;
        _nameLabel.ForeColor = scheme.Fore;
        _chipLabel.BackColor = scheme.Back;
        _chipLabel.ForeColor = scheme.Fore;
        if (_menu != null)
        {
            _menu.BackColor = scheme.Back;
            _menu.ForeColor = scheme.Fore;
            _menu.Font = new Font(family, 14);
            foreach (ToolStripItem item in _menu.Items)
                PaintMenuItem(item, scheme.Fore, scheme.Back);
        }
        foreach (Control control in Controls)
        {
            if (control is TableLayoutPanel layout) layout.BackColor = scheme.Back;
        }
    }

    private static void PaintMenuItem(ToolStripItem item, Color fore, Color back)
    {
        item.ForeColor = fore;
        item.BackColor = back;
        if (item is ToolStripMenuItem menuItem)
        {
            menuItem.DropDown.BackColor = back;
            menuItem.DropDown.ForeColor = fore;
            foreach (ToolStripItem child in menuItem.DropDownItems)
                PaintMenuItem(child, fore, back);
        }
    }

    private void ChooseAccessibility()
    {
        using var form = new Form
        {
            Text = "Toegankelijkheid: kleurenschema en lettertype",
            Width = 720, Height = 620,
            StartPosition = FormStartPosition.CenterParent
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 35));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var schemeLabel = new Label
        {
            Text = "Kleurenschema. Kies met de pijltjestoetsen, het voorbeeld verandert meteen mee:",
            AutoSize = true
        };
        var schemeList = new ListBox
        {
            Dock = DockStyle.Fill,
            AccessibleName = "Kleurenschema",
            Font = new Font("Segoe UI", 13f)
        };
        foreach (var scheme in Schemes)
        {
            schemeList.Items.Add(scheme.Name);
            if (scheme.Name == _schemeName) schemeList.SelectedIndex = schemeList.Items.Count - 1;
        }
        if (schemeList.SelectedIndex < 0) schemeList.SelectedIndex = 0;

        var dyslexiaCheck = new CheckBox
        {
            Text = "Dyslexievriendelijk lettertype (OpenDyslexic als dat er is, anders Comic Sans MS of Verdana)",
            AutoSize = true,
            Checked = _dyslexiaFont,
            AccessibleName = "Dyslexievriendelijk lettertype aan of uit"
        };

        var sizeLabel = new Label { Text = "Lettergrootte op het hoofdscherm:", AutoSize = true };
        var sizeBox = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Lettergrootte",
            Width = 260
        };
        sizeBox.Items.AddRange(new object[] { "Normaal", "Groot", "Extra groot" });
        sizeBox.SelectedIndex = _fontScale >= 1.4 ? 2 : _fontScale >= 1.15 ? 1 : 0;

        var preview = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Voorbeeld\r\nBram\r\nchipnummer",
            TextAlign = ContentAlignment.MiddleCenter,
            AccessibleName = "Voorbeeld van het gekozen kleurenschema en lettertype"
        };

        void UpdatePreview()
        {
            var scheme = Schemes[Math.Max(0, schemeList.SelectedIndex)];
            preview.ForeColor = scheme.Fore;
            preview.BackColor = scheme.Back;
            var oldDyslexia = _dyslexiaFont;
            _dyslexiaFont = dyslexiaCheck.Checked;
            var family = AccessibleFontFamily();
            _dyslexiaFont = oldDyslexia;
            double scale = sizeBox.SelectedIndex switch { 2 => 1.45, 1 => 1.2, _ => 1.0 };
            preview.Font = new Font(family, (float)(28 * scale), FontStyle.Bold);
        }
        schemeList.SelectedIndexChanged += (_, _) => UpdatePreview();
        dyslexiaCheck.CheckedChanged += (_, _) => UpdatePreview();
        sizeBox.SelectedIndexChanged += (_, _) => UpdatePreview();
        UpdatePreview();

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var save = new Button { Text = "Opslaan en sluiten", AutoSize = true, Height = 44 };
        var cancel = new Button { Text = "Annuleren", AutoSize = true, Height = 44, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) =>
        {
            _schemeName = Schemes[Math.Max(0, schemeList.SelectedIndex)].Name;
            _dyslexiaFont = dyslexiaCheck.Checked;
            _fontScale = sizeBox.SelectedIndex switch { 2 => 1.45, 1 => 1.2, _ => 1.0 };
            SaveAccessibility();
            ApplyAccessibility();
            form.Close();
            Speak("Toegankelijkheid bewaard. Kleurenschema " + _schemeName +
                  (_dyslexiaFont ? ", dyslexievriendelijk lettertype aan." : ", gewoon lettertype."));
        };
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);

        layout.Controls.Add(schemeLabel, 0, 0);
        layout.Controls.Add(schemeList, 0, 1);
        layout.Controls.Add(dyslexiaCheck, 0, 2);
        var sizeRow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        sizeRow.Controls.Add(sizeLabel);
        sizeRow.Controls.Add(sizeBox);
        layout.Controls.Add(sizeRow, 0, 3);
        layout.Controls.Add(preview, 0, 5);
        layout.Controls.Add(buttons, 0, 6);
        form.Controls.Add(layout);
        form.CancelButton = cancel;
        form.ActiveControl = schemeList;
        form.ShowDialog(this);
    }

}
