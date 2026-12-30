using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using static IslandBar.Strings;

namespace IslandBar;

public partial class MainWindow
{
    public static string PacksTitle=>T("Jeux à télécharger","Game downloads");
    GameStore packStore;
    readonly Dictionary<string,(GameOffer Offer,GamePack Pack)> installedPacks=[];
    GameOffer[] packOffers=[];
    CancellationTokenSource packRequest;
    WebView2CompositionControl packView;
    string removePack;
    FrameworkElement packHome;

    void ShowPacks(FrameworkElement home)
    {
        if (packHome!=null) return;
        packStore??=GameStore.Arcade();
        packHome=home;
        packHome.Visibility=Visibility.Collapsed;
        PackPanel.Visibility=Visibility.Visible;
        _=RefreshPacks();
    }

    void ClosePacks()
    {
        if (packHome==null) return;
        packRequest?.Cancel();
        packRequest=null;
        removePack=null;
        DisposePack();
        PackPanel.Children.Clear();
        PackPanel.Visibility=Visibility.Collapsed;
        packHome.Visibility=Visibility.Visible;
        packHome=null;
    }

    void DisposePack()
    {
        var old=packView;
        packView=null;
        old?.Dispose();
    }

    void ReturnFromPack()
    {
        if (packView!=null) { DisposePack(); ListPacks(); }
        else { ClosePacks(); UpdateLayout(); Apply(); }
    }

    static bool PackError(Exception ex)=>ex is IOException or HttpRequestException or UnauthorizedAccessException
        or InvalidDataException or OperationCanceledException or JsonException;

    async Task RefreshPacks(GameOffer install=null)
    {
        if (packRequest!=null) return;
        using var request=new CancellationTokenSource();
        packRequest=request;
        var token=request.Token;
        removePack=null;
        string message=null;
        ListPacks(install==null ? T("Actualisation…","Refreshing…") : T("Téléchargement…","Downloading…"));
        try
        {
            if (install!=null)
            {
                var pack=await packStore.Install(install,token);
                token.ThrowIfCancellationRequested();
                installedPacks[install.Id]=(install,pack);
                message=T($"{install.Title} est disponible hors ligne.",$"{install.Title} is ready offline.");
            }
            else
            {
                var local=new Dictionary<string,(GameOffer,GamePack)>();
                foreach (var id in packStore.LocalIds())
                    try { local[id]=await packStore.Open(id,token); }
                    catch (Exception ex) when (PackError(ex) && !token.IsCancellationRequested)
                    { message=T("Un jeu endommagé doit être téléchargé à nouveau.","Download the damaged game again."); }
                token.ThrowIfCancellationRequested();
                installedPacks.Clear();
                foreach (var pair in local) installedPacks.Add(pair.Key,pair.Value);
                try
                {
                    var cached=await packStore.Offers(false,token);
                    token.ThrowIfCancellationRequested();
                    packOffers=cached;
                }
                catch (Exception ex) when (PackError(ex) && !token.IsCancellationRequested) { packOffers=[]; }
                ListPacks(T("Actualisation…","Refreshing…"));
                var offers=await packStore.Offers(true,token);
                token.ThrowIfCancellationRequested();
                packOffers=offers;
            }
        }
        catch (Exception ex) when (PackError(ex))
        {
            message=install==null ? T("Catalogue indisponible. Les jeux installés restent accessibles.","Offline. Installed games remain available.") :
                T("Téléchargement impossible. Actualise le catalogue et réessaie.","Download failed. Refresh the catalog and try again.");
        }
        finally
        {
            if (packRequest==request)
            {
                packRequest=null;
                if (packView==null) ListPacks(message);
            }
        }
    }

    void ListPacks(string message=null)
    {
        if (packHome==null || shuttingDown || packView!=null) return;
        PackPanel.Children.Clear();
        var header=new DockPanel { Margin=new Thickness(2,3,2,12) };
        var back=MakeGameButton(T("‹  Jeux","‹  Games"),ReturnFromPack);
        header.Children.Add(back);
        var refresh=MakeGameButton(packRequest==null ? T("Actualiser","Refresh") : T("Annuler","Cancel"),
            ()=>{ if (packRequest==null) _=RefreshPacks(); else packRequest.Cancel(); });
        DockPanel.SetDock(refresh,Dock.Right);
        header.Children.Add(refresh);
        var title=GameText(T("Catalogue","Catalog"),16,true);
        title.HorizontalAlignment=HorizontalAlignment.Center;
        header.Children.Add(title);
        PackPanel.Children.Add(header);
        var rows=new StackPanel();
        foreach (var offer in packOffers.Concat(installedPacks.Values.Select(v=>v.Offer)).DistinctBy(o=>o.Id))
        {
            var id=offer.Id;
            bool installed=installedPacks.TryGetValue(id,out var local);
            bool update=installed && local.Offer.Version<offer.Version;
            var line=new DockPanel { Margin=new Thickness(0,7,0,0) };
            void Command(string label,Action action,bool primary=false,bool available=true)
            {
                var button=MakeGameButton(label,action,primary,label+" · "+offer.Title);
                button.Margin=new Thickness(5,0,0,0);
                button.Padding=new Thickness(9,4,9,4);
                EnableGameButton(button,available);
                DockPanel.SetDock(button,Dock.Right);
                line.Children.Add(button);
            }
            if (!installed || update)
                Command(update ? T("Mettre à jour","Update") : T("Télécharger","Download"),()=>_=RefreshPacks(offer),true,packRequest==null);
            if (installed)
            {
                if (!update)
                    Command(removePack==id ? T("Confirmer","Confirm") : T("Retirer","Remove"),()=>
                    {
                        if (removePack!=id) { removePack=id; ListPacks(); return; }
                        try { packStore.Remove(id); installedPacks.Remove(id); removePack=null; ListPacks(); }
                        catch (Exception ex) when (PackError(ex)) { ListPacks(T("Suppression impossible.","Removal failed.")); }
                    },false,packRequest==null);
                Command(T("Jouer","Play"),()=>_=LaunchPack(local.Offer,local.Pack),!update);
            }
            line.Children.Add(GameText(offer.Title,15,true));
            rows.Children.Add(line);
            var detail=GameText(offer.Description,12);
            detail.Margin=new Thickness(0,5,0,12);
            rows.Children.Add(detail);
        }
        PackPanel.Children.Add(new ScrollViewer { MaxHeight=398, Content=rows, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false });
        var footer=GameText(message??T("Ces jeux se mettent à jour séparément et restent disponibles hors ligne.",
            "These games update independently and work offline."),12);
        footer.Margin=new Thickness(0,8,2,10);
        AutomationProperties.SetLiveSetting(footer,AutomationLiveSetting.Polite);
        PackPanel.Children.Add(footer);
        UpdateLayout();
        Apply();
    }

    internal static string PackDocument(GamePack pack,bool reduced)
    {
        // Origine opaque, pas de navigation principale, de pont natif ni de ressources distantes.
        string document="<meta charset=utf-8><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; media-src data:; base-uri 'none'; form-action 'none'\">"+
            "<script>document.documentElement.lang='"+T("fr","en")+"';window.reduceMotion="+(reduced?"true":"false")+";</script>"+pack.Html;
        return "<!doctype html><style>body{margin:0;background:#141e25}iframe{border:0;width:100%;height:100%;position:absolute}</style>"+
            "<iframe sandbox=\"allow-scripts\" srcdoc=\""+WebUtility.HtmlEncode(document)+"\"></iframe>";
    }

    async Task LaunchPack(GameOffer offer,GamePack pack)
    {
        if (packView!=null || packHome==null) return;
        packRequest?.Cancel();
        removePack=null;
        PackPanel.Children.Clear();
        var header=new DockPanel { Margin=new Thickness(0,0,0,6) };
        header.Children.Add(MakeGameButton(T("‹  Catalogue","‹  Catalog"),ReturnFromPack));
        var title=GameText(offer.Title,16,true);
        title.Margin=new Thickness(10,0,0,0);
        header.Children.Add(title);
        PackPanel.Children.Add(header);
        var view=new WebView2CompositionControl { Height=475, AllowExternalDrop=false };
        packView=view;
        AutomationProperties.SetName(view,offer.Title);
        PackPanel.Children.Add(view);
        UpdateLayout();
        Apply();
        try
        {
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Trial.Profile,"ArcadeBrowser");
            var env=await CoreWebView2Environment.CreateAsync(null,root);
            if (view!=packView) return;
            await view.EnsureCoreWebView2Async(env);
            if (view!=packView) return;
            var core=view.CoreWebView2;
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.IsWebMessageEnabled=false;
            core.Settings.AreDefaultScriptDialogsEnabled=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.AreDefaultContextMenusEnabled=false;
            core.Settings.AreBrowserAcceleratorKeysEnabled=false;
            core.Settings.IsZoomControlEnabled=false;
            core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.DownloadStarting+=(_,e)=>e.Cancel=true;
            core.NewWindowRequested+=(_,e)=>e.Handled=true;
            core.LaunchingExternalUriScheme+=(_,e)=>e.Cancel=true;
            bool firstNavigation=true;
            core.NavigationStarting+=(_,e)=>
            {
                e.Cancel=!firstNavigation || !(e.Uri=="about:blank" || e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase));
                firstNavigation=false;
            };
            core.FrameNavigationStarting+=(_,e)=>e.Cancel=e.Uri!="about:srcdoc" && e.Uri!="about:blank";
            core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
            core.WebResourceRequested+=(_,e)=>e.Response=env.CreateWebResourceResponse(null,403,"Blocked","");
            core.NavigationCompleted+=(_,e)=>
            {
                if (e.IsSuccess || view!=packView) return;
                Dispatcher.BeginInvoke(()=>
                {
                    if (view!=packView) return;
                    DisposePack();
                    ListPacks(T("Le jeu ne peut pas s’ouvrir. Réessaie.","The game could not open. Try again."));
                });
            };
            var document=PackDocument(pack,Pace==0);
            if (Trial.Test) document+="<script>onmessage=e=>{if(e.data==='verified')document.title='verified'}</script>";
            core.NavigateToString(document);
            view.Focus();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (view!=packView) return;
            if (Trial.Test) throw;
            DisposePack();
            ListPacks(T("Ouverture impossible. Vérifie que Microsoft Edge WebView2 est installé.",
                "Could not open this game. Check that Microsoft Edge WebView2 is installed."));
        }
    }
}
