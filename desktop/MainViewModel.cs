// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Threading;
using OpenJamboree.Desktop.Core;

namespace OpenJamboree.Desktop;

public enum Screen { Setup, Working, Failed, Ready }

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>the texts in the current language</summary>
    public Strings L => Strings.Current;
    protected void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value; Changed(name); return true;
    }
}

/// <param name="optional">true while the installed game data makes the file unnecessary</param>
public sealed class InputRow(InputSpec spec, Func<bool> optional) : Observable
{
    public InputSpec Spec => spec;
    public string Name => L.InputName(spec.Id, spec.Label);
    string path = "";
    public string Path { get => path; set { if (Set(ref path, value)) Refresh(); } }
    public bool IsOk => path.Length > 0 && File.Exists(path);
    public bool IsGone => path.Length > 0 && !IsOk && !optional();
    public string Display => IsOk ? System.IO.Path.GetFileName(path) : optional() ? L.FileNotNeeded : path.Length == 0 ? L.NotPicked : L.FileGone;
    public void Refresh() => Changed("");
}

public sealed class SettingRow : Observable
{
    readonly SettingSpec spec; readonly IniFile ini;
    public string Name => L.Upstream(spec.Label);
    public string Help => spec.Help;
    public IReadOnlyList<string> Choices { get; }
    int selected;

    public SettingRow(SettingSpec spec, IniFile ini)
    {
        this.spec = spec; this.ini = ini;
        Choices = spec.Choices.Select(c => L.Upstream(c.Label)).ToList();
        // -1 (nothing selected) when the .ini holds a combination no choice describes, like a host's IP
        selected = spec.Choices.ToList().FindIndex(c => c.Set.All(kv => (ini.Get(kv.Key) ?? spec.Defaults.GetValueOrDefault(kv.Key, "")) == kv.Value));
    }

    public int Selected
    {
        get => selected;
        set { if (value >= 0 && Set(ref selected, value)) ini.Set(spec.Choices[value].Set); }
    }
}

public sealed class MainViewModel : Observable
{
    const int LogLines = 1500;
    const double WantedGb = 15;
    readonly GameSetup setup; readonly Settings settings; readonly Stopwatch clock = new(); readonly DispatcherTimer timer;
    CancellationTokenSource? running;
    Release? release;

    public MainViewModel(GameSetup setup, Settings settings)
    {
        this.setup = setup; this.settings = settings;
        Strings.Current = Strings.Match(settings.Language.Length > 0 ? settings.Language : Strings.SystemLanguage());
        Inputs = setup.Manifest.Inputs.Select(i => new InputRow(i, () => setup.HasGameData(Context)) { Path = settings.Inputs.GetValueOrDefault(i.Id, "") }).ToList();
        timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Changed(nameof(ElapsedText)));
        timer.Stop();
        screen = setup.IsReady(Context) ? Screen.Ready : Screen.Setup;
        LoadSettings();
    }

    // ---------------------------------------------------------------- what the window shows
    Screen screen; double progress; bool showLog, gameRunning, updating, canUpdate;
    Func<string>? phase, error, updateText;   // not the text itself, so it follows a change of language
    public Screen Screen { get => screen; private set { if (Set(ref screen, value)) foreach (var n in new[] { nameof(IsSetup), nameof(IsWorking), nameof(IsFailed), nameof(IsReady), nameof(ShowLogArea) }) Changed(n); } }
    public bool IsSetup => Screen == Screen.Setup;
    public bool IsWorking => Screen == Screen.Working;
    public bool IsFailed => Screen == Screen.Failed;
    public bool IsReady => Screen == Screen.Ready;
    public bool ShowLogArea => IsWorking || IsFailed;
    public IReadOnlyList<InputRow> Inputs { get; }
    public ObservableCollection<string> Log { get; } = [];
    public IReadOnlyList<SettingRow> SettingRows { get; private set; } = [];
    public double Progress { get => progress; private set { if (Set(ref progress, value)) Changed(nameof(Percent)); } }
    public string Percent => L.Percent(Progress);
    public string Phase => phase?.Invoke() ?? "";
    public string Error => error?.Invoke() ?? "";
    public bool HasError => error != null;
    void SetPhase(Func<string> text) { phase = text; Changed(nameof(Phase)); }
    void SetError(Func<string>? text) { error = text; Changed(nameof(Error)); Changed(nameof(HasError)); }
    void SetUpdateText(Func<string> text) { updateText = text; Changed(nameof(UpdateText)); Changed(nameof(HasUpdateText)); }
    public bool ShowLog { get => showLog; set => Set(ref showLog, value); }
    public bool IsUpdate { get; private set; }
    public string WorkingTitle => IsUpdate ? L.UpdatingTitle : L.WorkingTitle;
    public string ElapsedText => L.Elapsed(clock.Elapsed);
    public string VersionText => L.VersionLine(AppInfo.Version.ToString());
    public bool GameRunning { get => gameRunning; private set { if (Set(ref gameRunning, value)) { Changed(nameof(CanPlay)); Changed(nameof(PlayText)); } } }
    public bool CanPlay => !GameRunning && !updating;
    public string PlayText => GameRunning ? L.Playing : L.Play;
    public bool CanInstall => setup.CanRun(Context);
    public string UpdateText => updateText?.Invoke() ?? "";
    public bool HasUpdateText => updateText != null;
    public bool CanUpdate { get => canUpdate; private set => Set(ref canUpdate, value); }
    public string? ReleasePage => release?.PageUrl;
    public string InstallDir => settings.InstallDir;
    public string SpaceText { get { var gb = FreeGb(); return gb == null ? "" : gb < WantedGb ? L.LowSpace(gb.Value, WantedGb) : L.FreeSpace(gb.Value); } }
    public bool IsSpaceLow => FreeGb() < WantedGb;

    public IReadOnlyList<Strings> Languages => Strings.All;
    public Strings Language
    {
        get => Strings.Current;
        set
        {
            if (value == null || value == Strings.Current) return;   // null: the list between two states
            Strings.Current = value;
            settings.Language = value.Code; settings.Save();
            foreach (var i in Inputs) i.Refresh();
            LoadSettings();
            Changed("");   // every text
        }
    }

    PathContext Context => new(settings.InstallDir, Inputs.ToDictionary(i => i.Spec.Id, i => i.Path));

    double? FreeGb()
    {
        try
        {
            var dir = Path.GetFullPath(settings.InstallDir);
            while (!Directory.Exists(dir)) dir = Path.GetDirectoryName(dir) ?? throw new IOException();
            return new DriveInfo(dir).AvailableFreeSpace / 1e9;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    // ---------------------------------------------------------------- picking files
    /// <summary>one file for one row, or several dropped together: each goes where its name or extension says</summary>
    public void Pick(IReadOnlyList<string> files, InputRow? row = null)
    {
        if (row != null) { if (files.Count > 0) row.Path = files[0]; }
        else foreach (var (r, path) in Sort(files)) r.Path = path;
        foreach (var i in Inputs) settings.Inputs[i.Spec.Id] = i.Path;
        settings.Save();
        Changed(nameof(CanInstall));
    }

    IEnumerable<(InputRow, string)> Sort(IReadOnlyList<string> files)
    {
        foreach (var group in files.GroupBy(f => Path.GetExtension(f).TrimStart('.').ToLowerInvariant()))
        {
            var rows = Inputs.Where(i => i.Spec.Extensions.Contains(group.Key)).ToList();
            // dumps usually carry the title id in their name; an update's id is the game's with 0x800 added
            var ids = rows.SelectMany(r => r.Spec.TitleIds).ToList();
            bool IsUpdate(string f) => ids.Any(id => id.Length == 16 && Path.GetFileName(f).Contains(id[..13] + "800", StringComparison.OrdinalIgnoreCase));
            bool IsGame(string f) => ids.Any(id => Path.GetFileName(f).Contains(id, StringComparison.OrdinalIgnoreCase));
            var left = new List<string>();
            foreach (var f in group)
            {
                var r = rows.Find(x => IsUpdate(f) && x.Spec.Role == "update" || IsGame(f) && x.Spec.Role == "game");
                if (r == null) { left.Add(f); continue; }
                rows.Remove(r); yield return (r, f);
            }
            // no id in the names: fill the empty rows in order, the biggest file first (the base game)
            foreach (var (r, f) in rows.OrderBy(r => r.IsOk).Zip(left.OrderByDescending(f => new FileInfo(f).Length))) yield return (r, f);
        }
    }

    public void ChooseFolder(string picked)
    {
        settings.InstallDir = Package.ChooseInstallDir(picked);
        settings.Save();
        foreach (var n in new[] { nameof(InstallDir), nameof(SpaceText), nameof(IsSpaceLow), nameof(CanInstall) }) Changed(n);
        foreach (var i in Inputs) i.Refresh();
        if (setup.IsReady(Context)) { LoadSettings(); Screen = Screen.Ready; }
    }

    public void EditFiles()
    {
        foreach (var i in Inputs) i.Refresh();
        Changed(nameof(CanInstall)); Changed(nameof(SpaceText)); Changed(nameof(IsSpaceLow));
        Screen = Screen.Setup;
    }

    // ---------------------------------------------------------------- setup
    /// <summary>a newer launcher over an installed game: bring the game up to date without another click</summary>
    public Task ResumeUpdateAsync() => Screen == Screen.Setup && CanInstall
        && Version.TryParse(Package.InstalledVersion(settings.InstallDir), out var installed) && installed < AppInfo.Version
        ? SetupAsync(false) : Task.CompletedTask;

    public async Task SetupAsync(bool repair)
    {
        if (running != null || updating) return;
        if (!CanInstall) { EditFiles(); return; }
        IsUpdate = Package.InstalledVersion(settings.InstallDir) != null; Changed(nameof(WorkingTitle));
        Log.Clear(); SetError(null); Progress = 0; SetPhase(() => L.Upstream("Installing OpenJamboree")); ShowLog = false;
        Screen = Screen.Working; clock.Restart(); Changed(nameof(ElapsedText)); timer.Start();
        using var cancel = running = new CancellationTokenSource();
        try
        {
            await setup.RunAsync(Context, repair, e => Dispatcher.UIThread.Post(() => OnEvent(e)), cancel.Token);
            LoadSettings();
            Screen = Screen.Ready;
        }
        catch (OperationCanceledException) { EditFiles(); }
        catch (Exception e)
        {
            SetError(() => L.Upstream(e.Message));
            ShowLog = true;
            Screen = Screen.Failed;
        }
        finally { running = null; timer.Stop(); clock.Stop(); }
    }

    void OnEvent(SetupEvent e)
    {
        if (e.Fraction is { } f) { Progress = Math.Clamp(f, 0, 1); SetPhase(() => L.Upstream(e.Text)); return; }
        if (Log.Count >= LogLines) Log.RemoveAt(0);
        Log.Add(e.Text);
    }

    /// <summary>puts the window in a state that takes a real build to reach (the tests draw it)</summary>
    internal void Preview(Screen to, double fraction, string line, string failure)
    {
        OnEvent(new SetupEvent(fraction, line)); SetError(failure.Length == 0 ? null : () => L.Upstream(failure)); ShowLog = to == Screen.Failed; Screen = to;
    }

    public bool IsBusy => running != null;
    public void Cancel() { if (running == null) return; SetPhase(() => L.Cancelling); running.Cancel(); }
    public async Task StopAsync() { Cancel(); while (running != null) await Task.Delay(50); }

    // ---------------------------------------------------------------- playing
    void LoadSettings()
    {
        if (setup.Manifest.ConfigFile.Length == 0 || !setup.IsReady(Context)) return;
        var ini = new IniFile(setup.Manifest.ExpandPath(setup.Manifest.ConfigFile, Context));
        SettingRows = setup.Manifest.Settings.Select(s => new SettingRow(s, ini)).ToList();
        Changed(nameof(SettingRows));
    }

    public async Task PlayAsync()
    {
        if (!CanPlay) return;
        SetError(null);
        try
        {
            using var game = setup.StartGame(Context);
            GameRunning = true;
            await game.WaitForExitAsync();
            if (game.ExitCode is not 0 and var code) SetError(() => L.GameCrashed(code));
        }
        catch (Exception e) when (e is Win32Exception or SetupFailedException or InvalidDataException) { SetError(() => L.Upstream(e.Message)); }
        finally { GameRunning = false; LoadSettings(); }   // the in-game menu edits the same .ini
    }

    /// <summary>a folder the manifest names (game, logs, saves), or the game's own when it doesn't exist yet</summary>
    public string Folder(string name)
    {
        var dir = setup.Manifest.Folders.TryGetValue(name, out var p) ? setup.Manifest.ExpandPath(p, Context) : settings.InstallDir;
        while (!Directory.Exists(dir) && Path.GetDirectoryName(dir) is { } up) dir = up;
        return dir;
    }

    public string? SetupLog => Path.Combine(Folder("logs"), "setup.log") is var f && File.Exists(f) ? f : null;

    // ---------------------------------------------------------------- launcher updates
    public async Task CheckForUpdateAsync()
    {
        try { release = await Updater.CheckAsync(); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { return; }   // offline: play what's here
        if (release != null) OfferUpdate(release);
    }

    internal void OfferUpdate(Release r)
    {
        release = r; Changed(nameof(ReleasePage));
        SetUpdateText(() => L.UpdateAvailable(r.Version.ToString())); CanUpdate = true;
    }

    /// <returns>true when the new launcher is in place and started: this one has to close</returns>
    public async Task<bool> UpdateAsync()
    {
        if (release == null || updating || IsBusy || GameRunning) return false;
        // the setup step builds the game again for every release: with neither the files nor the data it would be lost
        if (IsReady && !CanInstall) { SetUpdateText(() => L.UpdateNeedsFiles); return false; }
        if (AppInfo.SelfPath is not { } self) return false;
        updating = true; CanUpdate = false; Changed(nameof(CanPlay));
        try
        {
            await Updater.InstallAsync(release, self, f => Dispatcher.UIThread.Post(() => { if (updating) SetUpdateText(() => L.Downloading(f)); }), CancellationToken.None);
            Updater.Restart(self);
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException or Win32Exception)
        {
            updating = false; CanUpdate = true; SetUpdateText(() => L.UpdateFailed(e.Message.Length > 0 ? L.Upstream(e.Message) : e.GetType().Name));
            return false;
        }
        finally { updating = false; Changed(nameof(CanPlay)); }
    }
}
