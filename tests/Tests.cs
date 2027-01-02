using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace IslandBar;

// Les règles de l'île, sans l'afficher. Code de sortie 0 = OK. Lancer : dotnet run --project tests ; echo $LASTEXITCODE
// Une ligne par cas dans une seule chaîne de && : en cas d'échec, couper la chaîne en deux pour trouver la ligne.
static class Tests
{
    static async Task CheckPacks()
    {
        var temp=System.IO.Directory.CreateTempSubdirectory("IslandBar-Arcade-");
        try
        {
            byte[] data=[];
            var store=new GameStore(temp.FullName,(_,token)=>Task.FromResult(data),true);
            GameOffer Version(int n)
            {
                data=JsonSerializer.SerializeToUtf8Bytes(new { format=3,id="test",version=n,html="<p>Offline</p>" });
                return new GameOffer("test",n,"Jeu","Game","Essai","Demo",data.Length,
                    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)));
            }
            var first=Version(1);
            await store.Install(first,default);
            var second=Version(2);
            data[0]^=1;
            try { await store.Install(second,default); throw new Exception("Damaged pack installed"); }
            catch (System.IO.InvalidDataException) { }
            if ((await store.Open("test",default)).Offer.Version!=1) throw new Exception("Previous pack lost");
            second=Version(2);
            try { GameStore.Decode(second,data); throw new Exception("Format 3 in legacy gallery"); }
            catch (System.IO.InvalidDataException) { }
            await store.Install(second,default);
            var offline=new GameStore(temp.FullName,(_,_)=>throw new Exception("Network request"),true);
            var saved=await offline.Open("test",default);
            if (saved.Pack.Version!=2 || saved.Pack.Html!="<p>Offline</p>") throw new Exception("Offline pack");
            offline.Remove("test");
            if (offline.LocalIds().Any()) throw new Exception("Pack removal");
        }
        finally { temp.Delete(true); }
    }

    [STAThread]
    static int Main()
    {
        GameTests.Run().GetAwaiter().GetResult();
        CheckPacks().GetAwaiter().GetResult();
        var t = new DateTime(2026, 1, 1);
        var main = new Monitor(@"\\.\DISPLAY1", 0, 0, 2560, 1392, true);
        var side = new Monitor(@"\\.\DISPLAY2", -1920, 156, 1920, 1236, false);
        var ok = PlayerSelection() && SteamActivity() && MotionAndProfiles() && Note.From(["Alice (#general, Serveur)", "salut\nça va"], t) is { Title: "Alice (#general, Serveur)", Body: "salut ça va", Initial: "A" }
            && Note.From([], t) is { Title: "Discord", Body: "", Initial: "D" }
            && Note.From(["😀 Bob"], t).Initial == "😀"
            && Note.From([""], t).Initial == ""
            && Note.From([], t, "WhatsApp") is { Title: "WhatsApp", AppName: "WhatsApp", Stamp: "WhatsApp · 00:00" }
            && new Note("a", "", t) { AppId = "com.squirrel.Discord.Discord" }.FromProcess("Discord")
            && new Note("a", "", t) { AppId = "5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App" }.FromProcess("WhatsApp")
            && !new Note("a", "", t) { AppId = "5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App" }.FromProcess("App!")
            && !new Note("a", "", t) { AppId = "Chrome" }.FromProcess("")
            && new Note("a", "", t) { AppId = "Chrome" }.FromProcess("chrome")
            && !new Note("a", "", t) { AppId = "OpenAI.Codex_2p2nqsd0c76g0!App" }.FromProcess("Code")
            && !new Note("a", "", t).FromProcess("IslandBar")
            && MainWindow.Accent([128, 128, 128, 255]) == Colors.White
            && MainWindow.Accent([0, 0, 200, 0]) == Colors.White
            && MainWindow.Accent([0, 0, 200, 255]) == Color.FromRgb(255, 64, 64)
            && MainWindow.Accent([200, 0, 0, 255, 200, 0, 0, 255, 0, 0, 200, 255]) == Color.FromRgb(64, 64, 255)
            && Updater.IsNewer("v1.2.0", new(1, 1, 0, 0))
            && !Updater.IsNewer("v1.1.0", new(1, 1, 0, 0))
            && !Updater.IsNewer("v1.0.9", new(1, 1, 0, 0))
            && !Updater.IsNewer("nimportequoi", new(1, 1, 0, 0))
            && !Updater.IsNewer(null, new(1, 1, 0, 0))
            && Updater.Parse(Asset("v1.2.0", GoodUrl, "sha256:" + Hash), new(1, 1, 0, 0)) is { Tag: "v1.2.0", Url: GoodUrl, Sha256: Hash }
            && Updater.Parse(Asset("v1.1.0", GoodUrl, "sha256:" + Hash), new(1, 1, 0, 0)) == null
            && Updater.Parse(Asset("v1.2.0", "https://pirate.example/IslandBar-Lite-Setup.exe", "sha256:" + Hash), new(1, 1, 0, 0)) == null
            && Updater.Parse(Asset("v1.2.0", "https://github.com/LKDM7/IslandBar-Lite/releases/download/../../../../pirate/x.exe", "sha256:" + Hash), new(1, 1, 0, 0)) == null
            && Updater.Parse(Asset("v1.2.0", GoodUrl, "md5:ab"), new(1, 1, 0, 0)) == null
            && !Updater.IsNewer("vv1.2.0", new(1,1,0))
            && !Updater.IsNewer("v1.2.0.0", new(1,1,0))
            && Updater.Parse(Asset("v1.3.0", GoodUrl, "sha256:" + Hash), new(1,1,0)) == null
            && Updater.Parse(Asset("v1.2.0", GoodUrl, "sha256:ab"), new(1,1,0)) == null
            && Updater.Parse(Asset("v1.2.0", GoodUrl, "sha256:" + new string('z',64)), new(1,1,0)) == null
            && Updater.Parse("{}", new(1,1,0)) == null
            && DownloadLimits() && PendingUpdate() && InstallResponse() && DisplayLanguage()
            && PreserveOtherEdition()
            && MainWindow.ThemeColor("bad") == MainWindow.ThemeColor(null)
            && Settings.Parse("""{"Motion":9,"Radius":-1,"Opacity":0,"Keys":null,"Mods":0,"Shortcut":333}""")
                is { Motion:2, Radius:12, Opacity:65, Keys.Count:0, Mods:3, Shortcut:0 }
            && JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(new Settings { Apps = { ["x"] = new("X", true) } })).Apps["x"] == new AppChoice("X", true)
            && JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(new Settings { Quiet = true })).Quiet
            && !JsonSerializer.Deserialize<Settings>("{\"Apps\":{}}").Quiet
            && Settings.Parse("{\"Apps\":{}}").QuietFullscreen // fichier d'avant le réglage : comportement inchangé
            && Settings.Parse("""{"Quiet":true,"QuietFullscreen":true}""") is { Quiet: true, QuietFullscreen: false }
            && Settings.Parse("""{"Quiet":true}""") is { Quiet: true, QuietFullscreen: false }
            && !Settings.Parse(JsonSerializer.Serialize(new Settings { QuietFullscreen = false })).QuietFullscreen
            && MixRow.Loudness(1) == 1 && MixRow.Loudness(0) == 0 && MixRow.Loudness(.0005) == 0 && Math.Abs(MixRow.Loudness(.0316) - .5) < .001 // mixeur : −30 dB à mi-jauge
            && MemoRoundTrip()
            && ShotsListed()
            && ShotSelection()
            && Settings.Parse("{}") is { LiteMemo: true, LiteShelf: true, LiteSteam: true }
            && Settings.Parse(JsonSerializer.Serialize(new Settings { LiteSteam = false })) is { LiteSteam: false }
            && Settings.Parse(JsonSerializer.Serialize(new Settings { LiteMemo = false })) is { LiteMemo: false, LiteShelf: true }
            && Settings.Parse(JsonSerializer.Serialize(new Settings { LiteShelf = false })) is { LiteMemo: true, LiteShelf: false }
            && MainWindow.Clock(TimeSpan.FromSeconds(3725)) == "62:05"
            && Avatars.PathIn(@"<toast><visual><binding><image placement='appLogoOverride' src='C:\Temp/a.png' /></binding></visual></toast>") == @"C:\Temp\a.png"
            && Avatars.PathIn("<toast><visual><binding><image src='file:///C:/Temp/a.png' /></binding></visual></toast>") == @"C:\Temp\a.png"
            && Avatars.PathIn("<toast><visual><binding><image src='file:///C%3A%5CTemp%5Ca.png' /></binding></visual></toast>") == @"C:\Temp\a.png"
            && Avatars.PathIn(@"<toast><visual><binding><image src='\\pirate\share\a.png' /></binding></visual></toast>") == null
            && Avatars.PathIn("<toast><visual><binding><image src='file:///%5C%5Cpirate%5Cshare%5Ca.png' /></binding></visual></toast>") == null
            && Avatars.PathIn("<toast><visual><binding><image src='file://pirate/share/a.png' /></binding></visual></toast>") == null
            && Avatars.PathIn("<toast><visual><binding><image src='https://pirate.example/a.png' /></binding></visual></toast>") == null
            && Avatars.PathIn("<toast><visual><binding></binding></visual></toast>") == null
            && Avatars.PathIn(null) == null
            && Avatars.Local("C:/Temp/a.png") == @"C:\Temp\a.png"
            && Avatars.Local(@"\\pirate\share\a.png") == null
            && Avatars.Local(null) == null
            && Memo.ListToggle("abc", 1) == (0, 0, "☐ ")
            && Memo.ListToggle("x\r\n☐ abc", 5) == (3, 2, "")
            && Memo.ListToggle("☑ fait", 0) == (0, 2, "")
            && Memo.ListEnter("☐ lait", 6) == (6, 0, "\r\n☐ ")
            && Memo.ListEnter("☑ lait", 4) == (4, 0, "\r\n☐ ") // coupe la ligne au curseur, la suite part sur une case vide
            && Memo.ListEnter("☐ ", 2) == (0, 2, "") // case vide : fin de la liste
            && Memo.ListEnter("a\n☐ \nb", 4) == (2, 2, "")
            && Memo.ListEnter("☐ lait", 1) == null
            && Memo.ListEnter("texte", 5) == null
            && Memo.Tick("☐ lait", 0) == (0, 1, "☑")
            && Memo.Tick("a\n☑ b", 2) == (2, 1, "☐")
            && Memo.Tick("a ☐ b", 2) == null
            && Memo.Tick("☐ lait", -1) == null
            && Memo.Tick("", 0) == null
            && ScriptNotes.Read("\0Build fini") == ("Build fini", null)
            && ScriptNotes.Read(@"C:\a.png" + "\0Build\nfini ") == ("Build fini", @"C:\a.png")
            && ScriptNotes.Read("ancien format") == ("ancien format", null)
            && AppVolume.Matches("Chrome", "chrome")
            && AppVolume.Matches("Spotify.exe", "Spotify")
            && AppVolume.Matches("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify")
            && !AppVolume.Matches("Chrome", "msedge")
            && !AppVolume.Matches("Chrome", "")
            && DiscordRpc.Link("123", "456") == "discord://-/channels/123/456"
            && DiscordRpc.Link(null, "456") == "discord://-/channels/@me/456"
            && DiscordRpc.Link("", "456") == "discord://-/channels/@me/456"
            && DiscordRpc.Link("123", "456&calc") == null
            && DiscordRpc.Link("1/../2", "456") == null
            && DiscordRpc.Link("123", null) == null
            && new Note("Alice", "2", t) { AppId = "a", Count = 3 }.Label == "Alice (3)"
            && new Note("Alice", "2", t) { AppId = "a" }.Label == "Alice"
            && new Note("Alice", "2", t) { AppId = "a" }.SameChat(new Note("Alice", "1", t) { AppId = "a" })
            && !new Note("Alice", "2", t) { AppId = "a" }.SameChat(new Note("Bob", "1", t) { AppId = "a" })
            && !new Note("Alice", "2", t) { AppId = "a" }.SameChat(new Note("Alice", "1", t) { AppId = "b" })
            && !new Note("IslandBar", "2", t).SameChat(new Note("IslandBar", "1", t))
            && Monitors.Place(side, 460, 1) == (-1190, 156)
            && Monitors.Place(new(@"\\.\DISPLAY1", 0, 0, 2560, 1392, true), 460, 1.5) == (1280 / 1.5 - 230, 0)
            && side.Number == 2
            && Monitors.Moved(main, new(500, 300), new(460, 700), 20, 1) == (270, 280, false)
            && Monitors.Moved(main, new(500, 1000), new(460, 700), 20, 1) == (270, 320, true)
            && Monitors.Moved(main, new(-50, -50), new(460, 700), 20, 1) == (0, 0, false)
            && Monitors.Moved(main, new(9000, 9000), new(460, 700), 20, 1) == (2100, 692, true)
            && Monitors.Moved(side, new(-1000, 300), new(460, 700), 20, 1) == (-1230, 280, false)
            && Monitors.Moved(main, new(1000, 1000), new(230, 350), 10, 2) == (885, 346, true)
            && Monitors.Moved(new(@"\\.\DISPLAY3", 0, 0, 400, 800, false), new(100, 100), new(460, 700), 20, 1) == (0, 80, false) // plus étroit que la fenêtre
            && Monitors.SideOf(main, 40, 136, 60, 1) == Side.Left
            && Monitors.SideOf(main, -30, 66, 60, 1) == Side.Left // lâchée au-delà du bord
            && Monitors.SideOf(main, 70, 400, 60, 1) == Side.None // large barre, bout gauche encore loin
            && Monitors.SideOf(main, 2170, 2504, 60, 1) == Side.Right // large barre, bout droit près du bord
            && Monitors.SideOf(main, 1232, 1328, 60, 1) == Side.None
            && Monitors.SideOf(side, -1900, -1866, 60, 1) == Side.Left
            && Monitors.SideOf(side, -90, -56, 60, 1) == Side.Right
            && Monitors.SideOf(main, 1600, 1680, 60, 1.5) == Side.Right // 2560 px à 150 % : 1707 unités
            && Monitors.Docked(main, 700, new(460, 700), false, 1) == (0, 350, 350, 1042)
            && Monitors.Docked(main, 100, new(460, 700), true, 1) == (2100, 0, 100, 1392)
            && Monitors.Docked(main, 1380, new(460, 700), false, 1) == (0, 692, 688, 700)
            && Monitors.Docked(main, 5000, new(460, 700), false, 1) == (0, 692, 700, 700)
            && Monitors.Docked(side, 700, new(460, 700), true, 1) == (-460, 350, 350, 886)
            && Monitors.Docked(main, 400, new(460, 700), true, 1.5) == (2560 / 1.5 - 460, 50, 350, 878)
            && Monitors.Docked(new(@"\\.\DISPLAY3", 0, 0, 400, 600, false), 100, new(460, 700), false, 1) == (0, 0, 100, 600) // écran plus bas que la fenêtre
            && Monitors.PillTop(350, 96, 1042, 700) == 302
            && Monitors.PillTop(10, 96, 1042, 700) == 6 // près du haut
            && Monitors.PillTop(660, 96, 672, 700) == 570 // écran utile plus bas que la fenêtre : la barre reste au-dessus de la barre des tâches
            && Monitors.PillTop(300, 900, 672, 700) == 6 // panneau plus haut que la place : collé en haut
            && Settings.Parse("{}").Side == Side.None
            && Settings.Parse("""{"Quiet":true,"Bar":{"X":1e3000,"Y":1}}""") is { Quiet: true, Bar: null }
            && Settings.Parse("""{"Side":99,"Quiet":true}""") is { Side: Side.None, Quiet: true }
            && !Settings.Parse("{}").FlatOnSide // par défaut, debout sur les côtés
            && Settings.Parse(JsonSerializer.Serialize(new Settings { Side = Side.Right, Bar = new(10, 20) })) is { Side: Side.Right, Bar: { } docked } && docked == new Point(10, 20)
            && Monitors.Nearest([main, side], -100, 500) == side
            && Monitors.Nearest([main, side], 100, 500) == main
            && Monitors.Nearest([main, side], -10, 50) == main // le trou au-dessus de l'écran de gauche
            && JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(new Settings { Bar = new(1.5, 2) })).Bar == new Point(1.5, 2)
            && JsonSerializer.Deserialize<Settings>("{}").Bar == null
            && Settings.Parse("{abimé") is { Quiet: false, Bar: null, Apps.Count: 0 }
            && Settings.Parse("") is { Apps.Count: 0 }
            && Settings.Parse("null") is { Apps.Count: 0 }
            && Settings.Parse("{\"Quiet\":true}").Quiet
            && Settings.Parse("{\"Bar\":\"pas un point\"}").Bar == null
            && Settings.Parse("{\"Apps\":{\"x\":{\"Name\":\"X\",\"Show\":true}}}").Apps["x"] == new AppChoice("X", true) // fichier d'une ancienne version
            && JsonSerializer.Serialize(Settings.Parse("{\"Mail\":\"a\",\"Tabs\":[\"b\"]}")).Contains("\"Mail\":\"a\",\"Tabs\":[\"b\"]") // clés inconnues gardées
            && !Settings.BannerOff("appli-qui-n-existe-pas")
            && SettingsLocked()
            && TaskbarSettings()
            && AppVolume.ProcessName(uint.MaxValue) == ""
            && AppVolume.ProcessOf("Spotify.exe") == "Spotify"
            && AppVolume.ProcessOf("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify") == "Spotify"
            && AppVolume.ProcessOf("Chrome") == "Chrome"
            && Sensors.AppName((uint)Environment.ProcessId) is { Length: > 0 }
            && Sensors.AppName(uint.MaxValue) == null
            && Math.Abs(MainWindow.BarScale(0, 0) - .35) < 1e-9
            && Math.Abs(MainWindow.BarScale(.3, 0) - 1) < 1e-9
            && Math.Abs(MainWindow.BarScale(.45, 0) - .675) < 1e-9
            // Étagère : les nouveaux devant dans leur ordre, sans double (casse ignorée), 48 au plus.
            && MainWindow.Stack([], ["", "relatif", "https://example.org", "C:\\bad\nname", @"C:\d", @"c:\D"]) is [@"C:\d"]
            && MainWindow.Stack([@"C:\a", @"C:\b"], [@"c:\B", @"C:\d", @"C:\d"]) is [@"c:\B", @"C:\d", @"C:\a"]
            && MainWindow.Stack([], Enumerable.Range(0, 60).Select(i => $@"C:\{i}").ToArray()) is { Count: 48 } full && full[0] == @"C:\0"
            && MainWindow.ShelfName(@"D:\") == @"D:\" && MainWindow.ShelfName(@"C:\x\Projet\") == "Projet" && MainWindow.ShelfName(@"C:\x\a.txt") == "a.txt"
            && Math.Abs(MainWindow.BarScale(.72, 2) - .675) < 1e-9; // 3e barre : un aller dure .48 s
        Console.WriteLine(ok ? "Tests OK" : "Tests KO");
        return ok ? 0 : 1;
    }

    static bool SteamActivity()
    {
        var dir = System.IO.Directory.CreateTempSubdirectory("IslandBar-Steam-");
        try
        {
            var log = System.IO.Path.Combine(dir.CreateSubdirectory("logs").FullName, "content_log.txt");
            var apps = dir.CreateSubdirectory("steamapps").FullName;
            var library = dir.CreateSubdirectory("Other");
            var manifest = System.IO.Path.Combine(library.CreateSubdirectory("steamapps").FullName, "appmanifest_42.acf");
            var stamp = DateTime.Now.AddSeconds(-5);
            string Line(string data) => $"[{stamp:yyyy-MM-dd HH:mm:ss}] AppID 42 {data}\r\n";
            void Append(string data) => System.IO.File.AppendAllText(log, Line(data));
            void Bytes(long n) => System.IO.File.WriteAllText(manifest,
                $"\"name\" \"Test jeu\"\n\"BytesToDownload\" \"1000\"\n\"BytesDownloaded\" \"{n}\"\n\"BytesToStage\" \"2000\"\n\"BytesStaged\" \"800\"");
            System.IO.File.WriteAllText(System.IO.Path.Combine(apps, "libraryfolders.vdf"),
                $"\"path\" \"{library.FullName.Replace(@"\", @"\\")}\"\n\"42\" \"1\"");
            const string begin = "update started : download 0/1000, store 0/0, stage 0/2000";
            const string end = "finished update, 1 mounted depots";
            Append(begin); Append(end); Append(begin);
            Bytes(150);
            var reader = new SteamDownloads();
            long ticks = 1000;
            SteamDownloads.Sample Read() => reader.Read(dir.FullName, stamp, ticks += 2000);
            if (Read() is not { Active: { Name: "Test jeu", Progress: 15 }, Finished.Count: 0 }) return false;
            // Steam préalloue le jeu mais laisse le compteur du manifeste à zéro.
            Bytes(0);
            var cache = dir.CreateSubdirectory("depotcache");
            var state = System.IO.Path.Combine(library.CreateSubdirectory("steamapps/downloading").FullName, "state_42_43.patch");
            var index = System.IO.Path.Combine(cache.FullName, "43_1234.manifest");
            var key = Enumerable.Repeat((byte)7, 20).ToArray();
            using (var output = new System.IO.BinaryWriter(System.IO.File.Create(index)))
            {
                output.Write(0x71F617D0);
                output.Write(29);
                output.Write(new byte[] { 10, 27, 50, 25, 10, 20 });
                output.Write(key);
                output.Write((byte)40);
                output.Write7BitEncodedInt(270);
            }
            using (var output = new System.IO.BinaryWriter(System.IO.File.Create(state)))
            {
                output.Write(0x32344F4D);
                output.Write(0);
                output.Write(1234UL);
                output.Write(0L);
                output.Write(key);
            }
            if (Read().Active.Progress != 0) return false; // enregistrement incomplet
            using (var output = new System.IO.BinaryWriter(System.IO.File.Open(state, System.IO.FileMode.Append)))
            {
                output.Write(0x104);
                output.Write(key);
                output.Write(0x204); // le même bloc ne compte qu’une fois
            }
            if (Read().Active.Progress != 27 || Read().Active.Progress != 27) return false;
            Append("update canceled : Disabled (Suspended)");
            if (Read().Active != null) return false;
            System.IO.File.WriteAllBytes(index, [0xD0, 0x17, 0xF6, 0x71, 1, 0, 0, 0, 10]);
            Bytes(150);
            Append(begin);
            if (Read().Active.Progress != 15) return false; // index illisible, reprise du compteur normal
            Bytes(350);
            if (Read().Active is not { Rate: 100, Remaining: 6.5 }) return false;
            Bytes(1000);
            if (Read().Active is not { Installing: true, Progress: 40, Remaining: null }) return false;
            Append("update canceled : Disabled (Suspended)");
            if (Read() is not { Active: null, Finished.Count: 0 }) return false;
            Append("update started : download 0/999999999999999999999, store 0/0, stage 0/100");
            Append(end);
            if (Read() is not { Active: null, Finished.Count: 0 }) return false;
            Append(begin);
            if (Read().Active == null) return false;
            System.IO.File.AppendAllText(log, Line(end).TrimEnd());
            if (Read().Finished.Count != 0) return false;
            System.IO.File.AppendAllText(log, "\n");
            return Read() is { Active: null, Finished: ["Test jeu"] } && Read().Finished.Count == 0;
        }
        finally { dir.Delete(true); }
    }

    static bool PlayerSelection()
    {
        MainWindow.PlayerId? manual = null;
        string Select(string[] players, string current = null, string pinned = null) =>
            MainWindow.SelectPlayer(players, ref manual, p => p.Split('/')[0], p => p.EndsWith("/playing", StringComparison.Ordinal), () => current, pinned);
        string[] both = ["Music/paused", "Video/playing"];
        if (Select(both, both[0]) != both[1] || manual != null) return false;
        manual = new("Music", 0);
        if (Select(both) != both[0] || Select([both[1], both[0]]) != both[0]) return false;
        if (Select([both[1]]) != both[1] || manual != null || Select(both) != both[1]) return false;
        manual = new("Video", 1);
        if (Select(["Video/playing", "Video/paused"]) != "Video/paused") return false;
        if (Select(["Video/playing"]) != "Video/playing" || manual != null) return false;
        manual = new("Video", 1);
        string[] duplicate = ["Video/paused", "Video/playing"];
        if (Select(duplicate, pinned: duplicate[0]) != duplicate[0] || manual?.Index != 0) return false;
        if (Select(["Video/other", "Music/playing"], pinned: duplicate[0]) != "Music/playing" || manual != null) return false;
        if (Select([], "stale") != null) return false;
        return Select(["A", "B"], "B") == "B" && Select(["A"]) == "A" && Select([]) == null;
    }

    static bool DisplayLanguage()
    {
        var previous = CultureInfo.CurrentUICulture;
        var region = CultureInfo.CurrentCulture;
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        var en = CultureInfo.GetCultureInfo("en-US");
        try
        {
            foreach (var tag in new[] { "fr-FR", "fr-CA", "fr-BE", "fr-CH", "en-US", "en-GB", "de-DE", "ja-JP" })
            {
                var french = tag.StartsWith("fr-", StringComparison.Ordinal);
                var other = french ? en : fr;
                CultureInfo.CurrentCulture = other;
                var id = (ushort)CultureInfo.GetCultureInfo(tag).LCID;
                CultureInfo.CurrentUICulture = Program.InterfaceCulture(id, other);
                if (CultureInfo.CurrentCulture != other ||
                    Strings.Home != (french ? "Accueil" : "Home") ||
                    Strings.Settings != (french ? "Réglages" : "Settings") ||
                    Strings.HideTaskbar != (french ? "Masquer automatiquement la barre des tâches" : "Automatically hide the taskbar") ||
                    Strings.Percent(42) != (french ? "42 %" : "42%") ||
                    Task.Run(() => Strings.MemoTab).Result != (french ? "Bloc-notes" : "Notepad"))
                    throw new InvalidOperationException($"Langue incorrecte pour {tag}");
            }
            return Program.InterfaceCulture(0x1400, fr).Name == "fr-FR"
                && Program.InterfaceCulture(0, CultureInfo.InvariantCulture).Name == "en-US";
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
            CultureInfo.CurrentCulture = region;
        }
    }

    static bool TaskbarSettings()
    {
        // Tester le cycle complet sans modifier la barre des tâches du poste de test.
        bool? requested = null;
        void Set(bool? value) => requested = value;
        var masked = MainWindow.TaskbarChoice(true, null, Set);
        if (!masked.On || requested != null || masked.Hint != Strings.TaskbarHint) return false;
        masked.Pick();
        if (requested != false) return false;
        var visible = MainWindow.TaskbarChoice(false, requested, Set);
        if (visible.On || visible.Hint != Strings.TaskbarHint) return false;
        visible.Pick();
        if (requested != true) return false;
        var refused = MainWindow.TaskbarChoice(false, requested, Set);
        if (refused.On || refused.Hint != Strings.TaskbarFailed) return false;
        var missing = MainWindow.TaskbarChoice(null, null, Set);
        missing.Pick();
        if (requested != true || missing.Hint != Strings.TaskbarUnavailable) return false;

        // Seul le bit ABS_AUTOHIDE change, même si Explorer fournit d’autres indicateurs.
        for (nint flags = 0; flags < 8; ++flags)
        {
            if (Taskbar.WithAutoHide(flags, true) != (flags | 1)) return false;
            if (Taskbar.WithAutoHide(flags, false) != (flags & ~1)) return false;
        }
        return true;
    }

    static bool MotionAndProfiles()
    {
        static double At(int hz)
        {
            double x = 96, v = 0;
            for (int i = 0; i < hz / 6; i++)
                (x, v) = MainWindow.Spring(x, v, 420, 1d / hz);
            return x;
        }
        var knob = MainWindow.StretchAtHalf(0, 14, 12, 14, 6);
        if (knob != (3d, 20d) || MainWindow.StretchAtHalf(12, 14, 0, 14, 6) != knob ||
            MainWindow.StretchAtHalf(200, 30, 0, 60, 32) != (84d, 77d) ||
            MainWindow.StretchAtHalf(4, 30, 4, 30, 32) != (4d, 30d)) return false;
        var gauge = new LiquidBar();
        gauge.Pour(1.2, 0);
        if (gauge.Level != 1 || gauge.Front != 1) return false;
        gauge.Pour(double.NaN, 0);
        if (gauge.Level != 0 || gauge.Front != 0) return false;
        var a = At(60);
        if (MainWindow.Attraction(0) != 0 || MainWindow.Attraction(60) != 0 ||
            MainWindow.Attraction(20) is <= 0 or >= 20 || MainWindow.Attraction(-20) != -MainWindow.Attraction(20)) return false;
        double up = MainWindow.SmoothBar(.35, 1, .06);
        double down = MainWindow.SmoothBar(1, .35, .06);
        if (up <= .35 || up >= 1 || down <= .35 || down >= 1 || up - .35 <= 1 - down ||
            MainWindow.SmoothBar(.5, 1, 0) != .5 || MainWindow.SmoothBar(.5, 1, .3) != 1 ||
            Math.Abs(MainWindow.SmoothBar(MainWindow.SmoothBar(.35, 1, .03), 1, .03) - up) > 1e-10) return false;
        if (Math.Abs(MainWindow.BarScale(.3 - .01, 0) - MainWindow.BarScale(.3 + .01, 0)) > 1e-9 ||
            MainWindow.BarScale(.29, 0) < .99) return false;
        if (a is < 395 or > 420 || Math.Abs(a - At(144)) > 1e-8) return false;
        var (p, speed) = MainWindow.Spring(a, 200, 28, .02);
        if (p >= a || speed >= 0 || p < 28) return false;
        var close = MainWindow.Spring(420, 0, 96, .12, closing: true);
        var open = MainWindow.Spring(96, 0, 420, .12);
        if (close.Position < 96 || close.Position - 96 >= 420 - open.Position) return false;
        var start = TimeSpan.FromSeconds(10);
        var end = TimeSpan.FromSeconds(20);
        var elapsed = TimeSpan.FromSeconds(2);
        if (MainWindow.PlaybackPosition(start, elapsed, end, 1.5) != TimeSpan.FromSeconds(13) ||
            MainWindow.PlaybackPosition(start, elapsed, end, 0) != start ||
            MainWindow.PlaybackPosition(start, -elapsed, end, 1) != start ||
            MainWindow.PlaybackPosition(start, end, end, 1) != end ||
            MainWindow.PlaybackPosition(start, elapsed, -end, 1) != TimeSpan.Zero ||
            MainWindow.PlaybackPosition(start, elapsed, end, double.NaN) != start ||
            MainWindow.PlaybackPosition(TimeSpan.MaxValue, elapsed, TimeSpan.MaxValue, 1) != TimeSpan.MaxValue) return false;
        var row = new MixRow("Radio", null, true, []) { ProcessKey = "radio" };
        row.Show(.25, true);
        var saved = new Settings();
        saved.AudioProfiles["Jeu"] = MainWindow.CaptureLevels([row]);
        row.Show(.8, false);
        var restored = Settings.Parse(JsonSerializer.Serialize(saved));
        var other = new MixRow("Reader", null, false, []) { ProcessKey = "reader" };
        other.Show(.7, true);
        var profile = restored.AudioProfiles["jeu"];
        profile["closed"] = new(.1f,false);
        int writes = 0;
        if (MainWindow.RestoreLevels([other, row],profile,(_,_) => writes++, ex => throw ex) != 1
            || writes != 1 || row.Level != .25 || !row.Muted || other.Level != .7 || !other.Muted) return false;
        return restored.AudioProfiles["jeu"]["RADIO"] == new MixLevel(.25f, true)
            && Settings.Parse("""{"AudioProfiles":{"X":{"bad":{"Level":3},"other":null}}}""").AudioProfiles.Count == 0;
    }

    static bool ShotSelection()
    {
        var shots = new[] { "a", "b", "c", "d" }.Select(name => new MainWindow.Shot(name, name, null)).ToArray();
        HashSet<string> selected = new(StringComparer.OrdinalIgnoreCase);
        string anchor = null;
        bool Pick(string name, System.Windows.Input.ModifierKeys keys) => MainWindow.PickFile(shots, name, keys, selected, ref anchor);
        const System.Windows.Input.ModifierKeys ctrl = System.Windows.Input.ModifierKeys.Control, shift = System.Windows.Input.ModifierKeys.Shift;
        return !Pick("b", 0) && selected.Count == 0
            && Pick("b", shift) && selected.SetEquals(["a", "b"])
            && Pick("b", ctrl) && selected.SetEquals(["a"])
            && Pick("d", ctrl) && selected.SetEquals(["a", "d"])
            && Pick("c", ctrl | shift) && selected.SetEquals(["a", "c", "d"])
            && Pick("b", shift) && selected.SetEquals(["b", "c", "d"])
            && Pick("gone", ctrl) && selected.SetEquals(["b", "c", "d"]);
    }

    // Les captures les plus récentes d'abord, sans les autres fichiers ; un dossier absent n'en donne aucune.
    static bool ShotsListed()
    {
        var dir = System.IO.Directory.CreateTempSubdirectory().FullName;
        try
        {
            foreach (var (name, minutes) in new[] { ("a.png", 3), ("b.JPG", 1), ("c.txt", 0), ("d.jpeg", 2) })
            {
                var file = System.IO.Path.Combine(dir, name);
                System.IO.File.WriteAllText(file, "");
                System.IO.File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-minutes));
            }
            return MainWindow.RecentShots(dir, 5).Select(f => f.Name).SequenceEqual(["b.JPG", "d.jpeg", "a.png"])
                && MainWindow.RecentShots(dir, 1).Single().Name == "b.JPG"
                && MainWindow.RecentShots(System.IO.Path.Combine(dir, "absent"), 5).Count == 0;
        }
        finally { System.IO.Directory.Delete(dir, true); }
    }

    // Dossier jetable : le vrai notes.txt n'est jamais touché.
    static bool MemoRoundTrip()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"islandbar-selftest-{Environment.ProcessId}", "notes.txt");
        try
        {
            var empty = Memo.Load(path) == "";
            Memo.Save(path, "première\nligne é");
            Memo.Save(path, "remplacée");
            return empty && Memo.Load(path) == "remplacée" && !System.IO.File.Exists(path + ".tmp");
        }
        finally { System.IO.Directory.Delete(System.IO.Path.GetDirectoryName(path), recursive: true); }
    }

    // Fichier verrouillé (antivirus, sauvegarde) : les défauts servent, mais Save ne doit pas écraser les vrais réglages.
    static bool PreserveOtherEdition()
    {
        const string input = """{"LiteGames":false,"LiteLevels":{"test":4},"LiteGrids":{"test.1.3":"310"},"Tabs":["HomeTab"],"Future":{"enabled":true}}""";
        var config = Settings.Parse(input);
        config.Quiet = true;
        var saved = JsonSerializer.SerializeToElement(config);
        return saved.GetProperty("Quiet").GetBoolean() && !saved.GetProperty("LiteGames").GetBoolean()
            && saved.GetProperty("LiteLevels").GetProperty("test").GetInt32() == 4
            && saved.GetProperty("LiteGrids").GetProperty("test.1.3").GetString() == "310"
            && saved.GetProperty("Tabs")[0].GetString() == "HomeTab"
            && saved.GetProperty("Future").GetProperty("enabled").GetBoolean();
    }

    static bool SettingsLocked()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"islandbar-selftest-settings-{Environment.ProcessId}.json");
        try
        {
            System.IO.File.WriteAllText(path, "{\"Quiet\":true}");
            var readable = Settings.Load(path);
            using var locked = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None);
            return readable is { Quiet: true, Unreadable: false } && Settings.Load(path) is { Quiet: false, Unreadable: true }
                && !Settings.Load(path + ".absent").Unreadable;
        }
        finally { System.IO.File.Delete(path); }
    }

    const string Hash = "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD";
    sealed class Counter : IProgress<Updater.Transfer>
    {
        public Updater.Transfer Last;
        public void Report(Updater.Transfer value) => Last = value;
    }

    sealed class CancelTransfer(CancellationTokenSource stop) : IProgress<Updater.Transfer>
    {
        public void Report(Updater.Transfer value) => stop.Cancel();
    }

    static bool InstallResponse()
    {
        var pending = System.IO.Path.GetTempFileName();
        System.IO.File.Delete(pending);
        string staged = null;
        var release = new Release("v1.2.0", GoodUrl, Hash);
        void Simulate(Release offer, Action<string> launch, CancellationTokenSource stop = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, GoodUrl);
            using var response = new HttpResponseMessage
            {
                RequestMessage = request,
                Content = new ByteArrayContent("abc"u8.ToArray())
            };
            Updater.InstallResponse(response, offer, stop?.Token ?? default, stop == null ? null : new CancelTransfer(stop),
                pending, launch).GetAwaiter().GetResult();
        }
        try
        {
            using var stop = new CancellationTokenSource();
            try { Simulate(release, path => staged = path, stop); return false; }
            catch (OperationCanceledException) { }
            try { Simulate(release with { Sha256 = new string('0',64) }, path => staged = path); return false; }
            catch (System.IO.InvalidDataException) { }
            if (staged != null || System.IO.File.Exists(pending)) return false;
            try { Simulate(release, path => { staged = path; throw new System.IO.IOException("Setup"); }); return false; }
            catch (System.IO.IOException) { }
            if (staged == null || System.IO.File.Exists(staged) || System.IO.File.Exists(pending)) return false;
            Simulate(release, path => staged = path);
            return System.IO.File.ReadAllText(staged) == "abc" && Updater.TakePending(pending) == release.Tag;
        }
        finally
        {
            System.IO.File.Delete(pending);
            if (staged != null && System.IO.File.Exists(staged))
            {
                System.IO.File.Delete(staged);
                System.IO.Directory.Delete(System.IO.Path.GetDirectoryName(staged));
            }
        }
    }

    static bool PendingUpdate()
    {
        var path = System.IO.Path.GetTempFileName();
        try
        {
            Memo.Save(path, "v1.13.1");
            if (Updater.TakePending(path) != "v1.13.1" || Updater.TakePending(path) != null) return false;
            Memo.Save(path, "invalid");
            return Updater.TakePending(path) == null && !System.IO.File.Exists(path);
        }
        finally { System.IO.File.Delete(path); }
    }

    static bool DownloadLimits()
    {
        using var src = new System.IO.MemoryStream("abc"u8.ToArray());
        using var dst = new System.IO.MemoryStream();
        var progress = new Counter();
        Updater.CopyBounded(src, dst, 3, default, 3, progress).GetAwaiter().GetResult();
        if (progress.Last != new Updater.Transfer(3, 3)) return false;
        src.Position = 0;
        try { Updater.CopyBounded(src, System.IO.Stream.Null, 4, default, 4).GetAwaiter().GetResult(); return false; }
        catch (System.IO.InvalidDataException) { }
        src.Position = 0;
        try { Updater.CopyBounded(src, System.IO.Stream.Null, 3, new CancellationToken(true)).GetAwaiter().GetResult(); return false; }
        catch (OperationCanceledException) { if (src.Position != 0) return false; }
        dst.Position = 0;
        if (!Updater.Verified(dst, Hash.ToLowerInvariant(), default).GetAwaiter().GetResult()) return false;
        dst.Position = 1;
        if (Updater.Verified(dst, Hash, default).GetAwaiter().GetResult()) return false;
        src.Position = 0;
        try { Updater.CopyBounded(src, dst, 2, default).GetAwaiter().GetResult(); return false; }
        catch (System.IO.InvalidDataException) { return dst.Length == 3; }
    }

    const string GoodUrl = "https://github.com/LKDM7/IslandBar-Lite/releases/download/v1.2.0/IslandBar-Lite-Setup.exe";

    static string Asset(string tag, string url, string digest) =>
        $$"""{"tag_name":"{{tag}}","assets":[{"name":"IslandBar-Lite-Setup.exe","browser_download_url":"{{url}}","digest":"{{digest}}"}]}""";
}
