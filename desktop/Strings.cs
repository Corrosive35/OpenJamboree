// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
// The launcher's own text, in French and English. prepare.py only speaks English: the phases it prints are translated
// here when known and shown as they are when not, so a new upstream phase still reads fine.
using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenJamboree.Desktop;

public static class Strings
{
    public static bool French { get; set; } = SystemLanguage().StartsWith("fr", StringComparison.OrdinalIgnoreCase);

    static string SystemLanguage()
    {
        if (OperatingSystem.IsWindows()) return CultureInfo.CurrentUICulture.Name;
        return new[] { "LC_ALL", "LC_MESSAGES", "LANG" }.Select(Environment.GetEnvironmentVariable).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "";
    }

    static string T(string fr, string en) => French ? fr : en;

    public static string Tagline => T("Jouez à Super Mario Party Jamboree sur PC, à partir de votre propre copie.", "Play Super Mario Party Jamboree on PC, from your own copy.");
    public static string Credits => T("SwitchRecomp par MZ Labs. Projet non officiel, sans lien avec Nintendo.", "SwitchRecomp by MZ Labs. Unofficial project, not affiliated with Nintendo.");
    public static string SourceLink => T("Code source et licence", "Source code and license");
    public static string VersionLine(string v) => T($"Version {v}", $"Version {v}");

    public static string SetupTitle => T("Ajoutez votre jeu", "Add your game");
    public static string SetupText => T("Choisissez les trois fichiers extraits de votre Switch, ou glissez-les ici. Ils restent sur ce PC.", "Pick the three files dumped from your own Switch, or drop them here. They stay on this PC.");
    public static string Browse => T("Parcourir", "Browse");
    public static string NotPicked => T("Aucun fichier choisi", "No file picked");
    public static string FileGone => T("Fichier introuvable, choisissez-le à nouveau", "File not found, pick it again");
    public static string InstallFolder => T("Dossier d'installation", "Install folder");
    public static string Change => T("Changer", "Change");
    public static string FreeSpace(double gb) => T($"{gb:0} Go libres", $"{gb:0} GB free");
    public static string LowSpace(double gb) => T($"{gb:0} Go libres, prévoyez au moins 15 Go", $"{gb:0} GB free, plan for at least 15 GB");
    public static string Install => T("Installer le jeu", "Install the game");
    public static string InstallHint => T("20 à 40 minutes la première fois. Gardez vos fichiers : les mises à jour en ont besoin.", "20 to 40 minutes the first time. Keep your files: updates need them.");

    public static string InputName(string id, string label) => id switch
    {
        "game" => T("Jeu de base (.nsp)", "Base game (.nsp)"),
        "update" => T("Mise à jour du jeu (.nsp)", "Game update (.nsp)"),
        "keys" => T("Vos clés (prod.keys)", "Your keys (prod.keys)"),
        _ => label,
    };

    public static string WorkingTitle => T("Installation en cours", "Installing");
    public static string UpdatingTitle => T("Mise à jour du jeu", "Updating the game");
    public static string WorkingHint => T("Vous pouvez continuer à utiliser votre PC. Cette étape n'est longue que la première fois.", "You can keep using your PC. Only the first time takes this long.");
    public static string Elapsed(TimeSpan t) => T($"Temps écoulé : {(int)t.TotalMinutes} min {t.Seconds:00} s", $"Elapsed: {(int)t.TotalMinutes} min {t.Seconds:00} s");
    public static string Details => T("Détails", "Details");
    public static string Cancel => T("Annuler", "Cancel");
    public static string Cancelling => T("Arrêt en cours...", "Stopping...");

    public static string FailedTitle => T("L'installation s'est arrêtée", "Setup stopped");
    public static string Retry => T("Réessayer", "Try again");
    public static string ChangeFiles => T("Changer les fichiers", "Change the files");
    public static string OpenLog => T("Ouvrir le journal", "Open the log");

    public static string ReadyTitle => T("Le jeu est prêt", "Ready to play");
    public static string Play => T("Jouer", "Play");
    public static string Playing => T("Jeu en cours", "Game running");
    public static string ReadyHint => T("En jeu, Échap ouvre les réglages : image, manettes, touches et réseau.", "In the game, Esc opens the settings: picture, controllers, keys and network.");
    public static string Saves => T("Sauvegardes", "Saves");
    public static string GameFolder => T("Dossier du jeu", "Game folder");
    public static string Repair => T("Réparer", "Repair");
    public static string GameCrashed(int code) => T($"Le jeu s'est fermé avec une erreur (code {code}). Le journal est dans le dossier du jeu.", $"The game closed with an error (code {code}). Its log is in the game folder.");

    public static string SettingName(string id, string label) => id == "online" ? T("Jeu en ligne", "Online play") : label;
    public static string ChoiceName(string settingId, string label) => !French || settingId != "online" ? label : label switch
    {
        "Off" => "Désactivé",
        "Automatic (join whoever hosts, or host)" => "Automatique (rejoindre l'hôte, ou héberger)",
        "I host" => "J'héberge",
        _ => label,
    };

    public static string UpdateAvailable(string v) => T($"La version {v} est disponible.", $"Version {v} is available.");
    public static string UpdateNeedsFiles => T("La mise à jour a besoin de vos .nsp et prod.keys. Choisissez-les à nouveau avec « Changer les fichiers ».", "The update needs your .nsp files and prod.keys. Pick them again with \"Change the files\".");
    public static string UpdateNow => T("Mettre à jour", "Update");
    public static string WhatsNew => T("Nouveautés", "What's new");
    public static string Downloading(double f) => T($"Téléchargement de la mise à jour : {f * 100:0} %", $"Downloading the update: {f * 100:0}%");
    public static string UpdateFailed(string why) => T($"La mise à jour a échoué : {why}", $"The update failed: {why}");

    public static string QuitTitle => T("Arrêter l'installation ?", "Stop the setup?");
    public static string QuitText => T("Le jeu n'est pas encore prêt. Ce qui est déjà compilé sera réutilisé la prochaine fois.", "The game isn't ready yet. What is already compiled is reused next time.");
    public static string QuitYes => T("Arrêter et quitter", "Stop and quit");
    public static string QuitNo => T("Continuer l'installation", "Keep installing");

    static readonly (Regex Pattern, string French)[] Phases =
    [
        (new(@"^Installing OpenJamboree$"), "Copie d'OpenJamboree"),
        (new(@"^Checking your copy of the game$"), "Vérification de votre copie du jeu"),
        (new(@"^Getting the compiler.*$"), "Téléchargement du compilateur (une seule fois)"),
        (new(@"^Unpacking your game.*$"), "Extraction de votre jeu (environ 5 Go, quelques minutes)"),
        (new(@"^Restoring missing game data.*$"), "Restauration des données du jeu"),
        (new(@"^Building the runtime$"), "Compilation du moteur"),
        (new(@"^Recompiling the game code.*$"), "Conversion du code du jeu"),
        (new(@"^Analyzing game code$"), "Analyse du code du jeu"),
        (new(@"^Generating game code: (\d+)/(\d+) chunks$"), "Conversion du code du jeu : $1 sur $2"),
        (new(@"^Compiling game code: (\d+)/(\d+) files$"), "Compilation du jeu : $1 fichiers sur $2"),
        (new(@"^Linking compiled game code$"), "Assemblage du jeu"),
        (new(@"^Pads and the short opening movie$"), "Manettes et vidéo d'introduction"),
        (new(@"^Listing the game's shaders.*$"), "Préparation des shaders"),
        (new(@"^(Already built|Ready)$"), "Terminé"),
    ];

    public static string Phase(string text)
    {
        if (!French) return text;
        foreach (var (pattern, fr) in Phases) if (pattern.IsMatch(text)) return pattern.Replace(text, fr);
        return text;
    }

    // the failures a player can fix; anything else stays in English with the log open below it
    static readonly (string Start, string French)[] Failures =
    [
        ("The base game and the update are swapped", "Le jeu de base et la mise à jour sont inversés."),
        ("The file picked as the base game is the update", "Le fichier choisi comme jeu de base est la mise à jour."),
        ("The file picked as the update is the base game", "Le fichier choisi comme mise à jour est le jeu de base."),
        ("The base game .nsp is another game", "Ce .nsp est un autre jeu. Choisissez Super Mario Party Jamboree."),
        ("The update .nsp is not a Super Mario Party Jamboree update", "Ce .nsp n'est pas une mise à jour de Super Mario Party Jamboree."),
        ("Your prod.keys can't open", "Vos prod.keys n'ouvrent pas ce fichier. Extrayez-les à nouveau de votre Switch après l'avoir mise à jour."),
        ("Unpacking the game failed: your prod.keys", "Vos prod.keys ne déchiffrent pas le jeu. Extrayez-les à nouveau de votre Switch après l'avoir mise à jour."),
        ("Unpacking the game failed: the disk is full", "Le disque est plein. Libérez de la place ou changez de dossier d'installation."),
        ("Unpacking the game failed: the .nsp looks damaged", "Le .nsp semble abîmé ou incomplet. Extrayez le jeu et sa mise à jour à nouveau."),
        ("Unpacking the game failed: no permission", "Accès refusé aux .nsp ou au dossier d'installation. Évitez Program Files et OneDrive."),
        ("Another launcher is already working", "Un autre launcher travaille déjà dans ce dossier."),
    ];

    public static string Failure(string text)
    {
        if (!French) return text;
        if (Regex.Match(text, @"^Your update is version v(\d+)\. OpenJamboree needs (\S+)") is { Success: true } m)
            return $"Votre mise à jour est en version v{m.Groups[1].Value}. Il faut la {m.Groups[2].Value} : mettez le jeu à jour sur votre Switch et extrayez-la à nouveau.";
        foreach (var (start, fr) in Failures) if (text.StartsWith(start, StringComparison.Ordinal)) return fr;
        return text;
    }
}
