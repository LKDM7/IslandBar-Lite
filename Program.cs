using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

namespace IslandBar;

static class Program
{
    [DllImport("kernel32")]
    static extern ushort GetUserDefaultUILanguage();

    internal static CultureInfo InterfaceCulture(ushort languageId, CultureInfo fallback)
    {
        // Windows peut renvoyer un identifiant sans nom de culture (pack de langue complémentaire).
        var ui = fallback;
        if (languageId is not (0 or 0x1400)) // LOCALE_CUSTOM_UI_DEFAULT
        {
            try { ui = CultureInfo.GetCultureInfo(languageId); }
            catch (CultureNotFoundException) { }
        }
        return ui.TwoLetterISOLanguageName is "fr" or "en" ? ui : CultureInfo.GetCultureInfo("en-US");
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--restore-banners"])
        {
            using var restore = new Mutex(true, @"Local\" + Trial.Profile + ".Main", out var alone);
            if (!alone) return 1;
            Settings.Load().SetBanners(show: true);
            return 0;
        }
        if (args.FirstOrDefault() == "--notify")
        {
            var icon = args.Length > 2 && args[1] == "--icon" ? System.IO.Path.GetFullPath(args[2]) : null; // chemin complet : l'île ne tourne pas dans le même dossier
            return ScriptNotes.Send(string.Join(" ", args.Skip(icon == null ? 1 : 3)), icon); // sans guillemets, le texte arrive en plusieurs morceaux
        }
        if (args is ["--quit"]) return Trial.Stop();
        if (args is ["--guardian", var pid, var ticks] && int.TryParse(pid, out var owner) && long.TryParse(ticks, out var start))
            return Trial.Guard(owner, start);
        using var instance = new Mutex(true, @"Local\" + Trial.Profile + ".Main", out var first);
        if (!first) return Trial.Reopen();
        // Avant les x:Static du XAML. Les formats régionaux de l'utilisateur restent inchangés.
        var ui = InterfaceCulture(GetUserDefaultUILanguage(), CultureInfo.CurrentUICulture);
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = ui;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(ui.IetfLanguageTag)));

        // Sans la carte graphique : 25 Mo de moins, et pas plus de CPU pour une fenêtre aussi petite.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var application = new Application();
        using var window = new MainWindow();
        return application.Run(window);
    }

}
