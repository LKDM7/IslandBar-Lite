<p align="center">
  <img src="assets/logo/logo-256.png" width="76" alt="">
</p>

<h1 align="center">IslandBar Lite</h1>

<p align="center">
  Contrôle ta musique, retrouve tes captures et coche tes tâches depuis la barre en haut de ton écran Windows 11.
</p>

<p align="center">
  <a href="https://github.com/LKDM7/IslandBar-Lite/releases/latest/download/IslandBar-Lite-Setup.exe"><strong>Télécharger pour Windows x64</strong></a> ·
  <a href="#raccourcis">Raccourcis</a> ·
  <a href="README.en.md">English</a>
</p>

<p align="center">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="assets/demo/home-fr.png">
    <img src="assets/demo/home-fr.gif" width="460" alt="Le volume passe de 32 à 72 %. Le lecteur se met en pause puis reprend, et la barre se réduit au titre en cours et au nombre de notifications.">
  </picture>
</p>
<p align="center"><em>Démonstrations d’IslandBar Lite avec des données fictives</em></p>

## Installation

Télécharge [IslandBar-Lite-Setup.exe](https://github.com/LKDM7/IslandBar-Lite/releases/latest) depuis GitHub et lance-le sous **Windows 11 x64**. L’installateur inclut .NET et fonctionne sans droits administrateur. Il n’est pas signé. L’assistant propose de lancer la barre au démarrage de Windows.

Appuie sur **Ctrl + Alt** et la touche à gauche du **1** pour ouvrir ou fermer le panneau (**²** sur un clavier AZERTY français). Utilise **Tab** ou **Maj + Tab** pour changer d’onglet. Sur la barre réduite, la molette règle le volume du lecteur et le clic central met la musique en pause ou la relance.

Dans **Réglages → Modules**, masque les onglets que tu n’utilises pas. Si tu désactives Étagère, Bloc-notes et Jeux, la barre retrouve sa disposition sans onglets.

Pour garder la barre des tâches de Windows visible, fais un clic droit sur IslandBar, puis désactive **Système → Masquer automatiquement la barre des tâches**. Windows conserve ce choix après la fermeture de Lite. [Nouveautés de la version 1.13.2](releases/v1.13.2.md).

**Effacement groupé** · Clique deux fois en quatre secondes pour vider les notifications ou retirer tous les éléments de l’étagère. Si la liste change, confirme à nouveau. L’étagère conserve les fichiers sur le disque.

## Choisir ses mini-jeux

Ouvre **Jeux à télécharger** pour les versions autonomes de Machine à sous et Plinko. Choisis **Actualiser**, puis **Télécharger**, **Jouer** ou **Mettre à jour**. La première installation du lecteur nécessite une mise à jour de la barre et Microsoft Edge WebView2. Les jeux compatibles peuvent ensuite évoluer indépendamment d’IslandBar. Quitter le lecteur termine la partie.

L’ouverture de ce catalogue contacte [IslandBar Games](https://github.com/LKDM7/IslandBar-Games) sur GitHub. IslandBar vérifie chaque fichier téléchargé avec l’empreinte du catalogue. Les jeux restent disponibles hors ligne dans `%LOCALAPPDATA%\IslandBar\Arcade` jusqu’à leur retrait. Le lecteur utilise un profil WebView2 dédié dans `ArcadeBrowser`. Les scores ne sont pas envoyés au catalogue.

Ouvre **Jeux**. Si tu n’as encore rien installé, le catalogue s’ouvre directement. Clique sur la vignette du jeu de ton choix pour le télécharger. Une fois le fichier vérifié, le jeu apparaît dans **Mes jeux**. Clique sur **Jouer** pour lancer la partie dans la barre, même hors ligne.

<p align="center">
  <img src="assets/demo/games-catalog.png" width="285" alt="Jeux disponibles dans le catalogue et boutons de téléchargement">
  <img src="assets/demo/games-sudoku.png" width="285" alt="Grille de sudoku et clavier de saisie dans Lite">
</p>

Pour en choisir un autre, clique sur **Catalogue**. Seuls les jeux qui restent à installer y figurent. **Actualiser** recherche les nouveautés du dépôt [IslandBar Games](https://github.com/LKDM7/IslandBar-Games). Les mises à jour de jeux sont facultatives.

Pour les jeux en mouvement, utilise les flèches ou fais glisser le pointeur sur le plateau. **Espace** démarre ou met en pause la partie. Changer d’onglet ou replier IslandBar la met en pause. **G** ou **Échap** revient à **Mes jeux**. Pour désinstaller un jeu, choisis **Retirer → Supprimer**. Pour masquer l’onglet, désactive **Jeux** dans **Réglages → Modules**.

- **Serpent, Blocs et Labyrinthe** reprennent les commandes de Full. Dans Blocs, **C** échange la pièce en réserve et **Entrée** fait tomber la pièce.
- Dans **Démineur**, ouvre une case avec le clic gauche et marque-la avec le clic droit. Dans **Fusion**, utilise **Retour arrière** pour annuler un coup.
- **Éclats et Traversée** se jouent à la souris ou avec les flèches et **Espace**. **Ctrl + Z** annule un coup et **R** recommence le niveau.
- Dans **Sudoku**, appuie sur **P** pour choisir parmi 15 grilles, sélectionne une case et saisis un chiffre. **Suppr** efface la case, **Ctrl + Z** annule le dernier coup et **H** donne un indice.
- **Blackjack et Roulette** utilisent chacun 100 jetons fictifs au démarrage. Il n’y a ni achat ni gain en argent réel. Au blackjack, **Espace** distribue ou tire, **Entrée** permet de rester et **D** double la mise. À la roulette, choisis un jeton et clique sur un numéro (35:1), entre deux numéros voisins (17:1) ou au croisement de quatre cases (8:1). Un clic droit retire un jeton. **Espace** lance la roue et **Même mise** reprend les paris du tour précédent. À zéro, le solde revient automatiquement à 100 jetons.

## Rassembler des fichiers dans l’Étagère

Glisse un dossier, un document ou une image sur la barre. Pour les déposer ensemble, maintiens le clic sur **Tout glisser** et déplace le pointeur vers l’application de destination. Sous les fichiers, tu retrouves les 30 dernières captures enregistrées par Windows.

<p align="center">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="assets/demo/shelf-fr.png">
    <img src="assets/demo/shelf-fr.gif" width="460" alt="Un dossier, un document et une image rejoignent l’Étagère. Une nouvelle capture de la liste de tâches apparaît dessous.">
  </picture>
</p>

**Tout retirer** vide la liste des fichiers et conserve les originaux.

Dans **Captures**, clique sur **Sélectionner** puis coche les vignettes de ton choix. Fais glisser une vignette cochée pour déposer la sélection dans une autre application. **Ctrl + clic** ajoute ou retire une capture, **Maj + clic** sélectionne une plage et **Ctrl + A** sélectionne les captures affichées. **Échap** quitte la sélection. La corbeille demande confirmation avant de retirer les captures cochées. Hors sélection, elle vise toutes les captures affichées.

## Créer une liste dans le Bloc-notes

Écris une tâche et clique sur **Case**. Appuie sur **Entrée** pour ajouter la suivante, puis clique sur une case pour la cocher. La note s’enregistre sur ce PC une seconde après ta dernière frappe. **Tout copier** place la liste dans le presse-papiers.

<p align="center">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="assets/demo/memo-fr.png">
    <img src="assets/demo/memo-fr.gif" width="460" alt="Création de trois tâches pour une présentation, puis validation des deux premières.">
  </picture>
</p>

## Enregistrer un profil audio

Dans **Accueil**, ouvre **Mixeur** sous le lecteur. Règle chaque application, puis clique sur **+ Profil**, donne-lui un nom et appuie sur **Entrée**. Clique ensuite sur son nom pour rétablir les niveaux des applications ouvertes. Le volume général du PC reste inchangé.

<p align="center">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="assets/demo/mix-fr.png">
    <img src="assets/demo/mix-fr.gif" width="460" alt="Le volume de Studio descend à 30 %, le navigateur passe en mode muet et le profil Montage est enregistré.">
  </picture>
</p>

## Piloter la musique depuis la barre

Pendant la lecture, survole la barre réduite pour passer au titre précédent, mettre en pause, reprendre ou passer au titre suivant. Les boutons disparaissent quand tu éloignes le pointeur. Pour les masquer en permanence, désactive **Commandes musicales au survol** dans **Réglages → Apparence et raccourcis**.

Dans **Accueil**, clique sur **Lecteur automatique** ou appuie sur `P` pour choisir une application parmi les lecteurs détectés par Windows. Le choix reste actif même en pause. Si le lecteur se ferme, la barre repasse en mode automatique.

## Suivre un téléchargement Steam

Quand Steam télécharge un jeu, la barre affiche son nom, une jauge et le pourcentage reçu. Les titres trop longs défilent. Survole la barre réduite pour voir le débit et le temps restant estimé quand ces données sont disponibles. Dans **Accueil**, clique sur la ligne du jeu pour ouvrir les téléchargements Steam.

Pendant l’installation, une boîte remplace la flèche. Quand Steam confirme la fin, la jauge se transforme en coche verte puis une notification apparaît. Une pause ne déclenche pas la coche. Pour couper le suivi, désactive **Steam** dans **Réglages → Modules**.

## Réglages et fonctionnalités

[Raccourcis](#raccourcis) · [Scripts](#notifications-depuis-un-script) · [Compilation](#compiler-depuis-les-sources) · [Confidentialité](#confidentialité) · [Limites](#limites-connues)

<details>
<summary><strong>Apparence, animations et profils audio</strong></summary>

Dans **Réglages → Apparence et raccourcis**, choisis une teinte ou la couleur de la pochette, active le verre dépoli et règle l’opacité, les coins et les animations. Tu peux aussi afficher la barre sur tous les écrans ou la réduire jusqu’au survol. Le raccourci global et les touches de lecture se règlent séparément. Sur la barre fermée, la molette règle le volume, Maj + molette change de piste et le clic central lance ou suspend la lecture.

Clique dans un espace libre en haut du panneau pour le réduire. La barre accompagne les changements de titre et de pochette. La progression suit la vitesse de lecture et les transitions des notifications et des réglages sont plus fluides.

Dans **Mixeur**, règle le volume et le mode muet des applications, puis clique sur **+ Profil**. Donne un nom au profil et appuie sur Entrée. Un clic sur son nom applique les réglages aux applis présentes, identifiées par leur nom de processus. Les applis ouvertes plus tard restent inchangées jusqu’au prochain clic. Le volume général et le périphérique de sortie restent inchangés. Pour actualiser un profil, réutilise son nom et confirme le remplacement. Deux clics sur **×** le suppriment.

L’animation de la barre suit le temps écoulé entre les images. Les transitions respectent la désactivation des animations de Windows et le réglage **Animations** du Studio.

</details>

<details>
<summary><strong>Notifications, musique, écrans et mises à jour</strong></summary>

- **Étagère**. Dépose des fichiers ou dossiers sur la barre et glisse-les ensuite vers une autre application. Seuls leurs chemins sont enregistrés dans `shelf.txt` (48 éléments au maximum). Les 30 dernières captures du dossier Windows apparaissent en dessous. Un clic ouvre une capture dans ton application par défaut.
- **Bloc-notes**. Écris une note ou une liste à cocher. Le texte est enregistré automatiquement dans `notes.txt`.
- **Réglages › Modules**. Active ou masque chaque onglet séparément. Les données restent dans `%APPDATA%\IslandBar` et sont partagées avec la version complète. Les interrupteurs sont propres à Lite.
- **Musique :** titre, pochette, égaliseur animé, lecture/pause, piste précédente et suivante. La barre de progression est cliquable, si le lecteur l'accepte, et prend la couleur de la pochette comme l'égaliseur. Au survol, les barres de lecture et de volume montrent la valeur visée avant le clic. Elle suit tout lecteur qui publie ses contrôles média à Windows, comme un navigateur. Un clic sur la pochette ramène le lecteur au premier plan et, dans un navigateur, sélectionne l'onglet qui joue.
- **Notifications :** toutes les applications par défaut (Discord, WhatsApp, Teams, mails...). Les réglages permettent de retirer celles qu'on ne veut pas voir. Auteur, message et image s'affichent 5 secondes. Le nombre de notifications non lues reste visible sur la barre. Plusieurs messages de la même personne tiennent sur une seule ligne, par exemple « Alice (3) ». Effacée ou ouverte depuis l'île, une notification quitte aussi le centre de notifications de Windows. Ouvrir soi-même l'application la marque comme lue, sauf si elle est arrivée pendant que l'application était déjà devant toi.
- **Notifications depuis tes scripts :** `IslandBar.exe --notify "Build terminé"` affiche ton propre message. Voir [Notifications depuis un script](#notifications-depuis-un-script).
- **Micro et caméra :** un point orange pour le micro et un point vert pour la caméra s'affichent quand une application les utilise, comme sur iPhone. Son nom apparaît au survol de la barre.
- **Accès au salon :** cliquer sur une notification Discord ouvre directement son salon ou sa conversation privée. Pour une autre application, le clic ouvre l'application.
- **Volume par application :** le réglage agit seulement sur l'application en lecture, pas sur le son général du PC.
- **Sortie audio :** passe du casque aux enceintes depuis le panneau. Contrairement au volume, ce choix vaut pour tout le PC.
- **Mixeur :** la ligne Mixeur, sous la musique, déplie le volume de chaque appli qui a du son ouvert (Chrome, Discord, un jeu...), avec son icône et un bouton pour la couper. Celles qui jouent en ce moment passent devant, et le son que chacune produit à l'instant s'affiche en vert dans sa jauge. La liste se relit à chaque ouverture ; le volume général du PC n'est jamais touché.
- **Ne pas déranger**. Dans les réglages, choisis **Désactivé**, **En plein écran** ou **Toujours**. Les notifications reçues en mode silencieux restent disponibles dans le panneau.
- **Choix de l'écran :** avec plusieurs écrans, les réglages permettent de choisir celui où s'affiche la barre.
- **Barre déplaçable :** maintiens le clic sur la barre, ou sur le fond du panneau, puis fais-la glisser. Sa place est gardée, et dans la moitié basse de l'écran le panneau s'ouvre vers le haut. Posée contre le bord gauche ou droit, elle se met debout (ou reste horizontale avec le réglage « Barre horizontale sur les côtés »), et la bulle comme le panneau s'ouvrent vers l'intérieur, à la hauteur où tu l'as lâchée. Pour la remettre en haut au centre, repose-la près de cet endroit ou choisis son écran dans les réglages.
- **Mises à jour** · Au lancement puis toutes les six heures, Lite vérifie les versions publiées sur GitHub. Clique sur la notification pour installer la mise à jour et relancer Lite. La vérification manuelle reste disponible dans **Réglages → Rechercher une mise à jour**. Suis la progression et annule le téléchargement dans les réglages. En cas d’échec, choisis **Réessayer**. Lite vérifie la version au démarrage suivant. Seul le numéro attendu est conservé dans « %APPDATA%\IslandBar\lite-update.pending » jusqu’à cette vérification.
- **Réglages → Masquer les aperçus** cache le texte et l’avatar des notifications Windows, des scripts et des alertes de l’étagère et de fin de téléchargement Steam. Le nom de l’application reste visible. Ce réglage concerne les bulles et la liste dans Lite. Il ne modifie ni les bannières Windows ni les autres onglets.
- **Discrétion :** sans rien à afficher, la barre est invisible et les clics passent au travers. Elle ne vole jamais le focus, sauf quand tu l'ouvres.
- **Langues** · À chaque démarrage, IslandBar Lite reprend la langue d’affichage de Windows. Toutes les variantes du français sont reconnues. Pour les autres langues, l’interface est en anglais. Après un changement de langue dans Windows, relance IslandBar Lite une fois le changement appliqué.

</details>

Pour désinstaller IslandBar Lite, passe par **Paramètres Windows → Applications**. La désinstallation efface aussi le jeton Discord.

## Raccourcis

`Ctrl + Alt + ²` ouvre ou ferme le panneau. La touche est celle à gauche de `1`, quelle que soit la disposition du clavier.

À l’ouverture avec ce raccourci, le pointeur se place au centre du panneau, sauf si tu bouges la souris pendant l’ouverture ou maintiens un bouton enfoncé.

| Touche | Action |
|---|---|
| `Tab` / `Maj + Tab` | Onglet suivant / précédent |
| `Espace` | Lecture / pause |
| `←` `→` | Piste précédente / suivante |
| `↑` `↓` | Volume de l'application, par pas de 5 % |
| `S` | Dérouler la liste des sorties audio |
| `P` | Choisir le lecteur multimédia depuis l’accueil |
| `Entrée` | Ouvrir la notification la plus récente depuis l’accueil |
| `Suppr` | Appuie deux fois en quatre secondes sur l’accueil pour effacer les notifications, y compris dans Windows |
| `Échap` | Fermer le panneau |

Pour effacer une seule notification, maintiens le clic gauche sur sa ligne ou sa bulle, glisse vers la gauche ou la droite et relâche quand **Effacer** apparaît. Ramène-la au centre pour annuler. La notification disparaît aussi du centre de notifications Windows.

Quand la barre est visible, un clic l'ouvre aussi. L'engrenage du panneau, ou un clic droit sur la barre, ouvre les réglages du Studio, des notifications et du système. Une application y apparaît dès sa première notification. Tous ces choix restent enregistrés.

## Notifications depuis un script

Tant qu'IslandBar Lite tourne, n'importe quel script peut lui envoyer un message :

```powershell
& "$env:LOCALAPPDATA\Programs\IslandBar\IslandBar.exe" --notify "Build terminé"
```

Le message s'affiche comme une notification, dans la limite de 300 caractères. Le code de sortie vaut 0 si le message est passé, 1 si IslandBar Lite n'est pas lancée. Seul ton compte Windows peut écrire à la barre.

Pour afficher une image à la place du logo d'IslandBar Lite, ajoute `--icon` juste après `--notify`, suivi d'un PNG ou d'un JPG présent sur ton PC (pas sur un partage réseau) :

```powershell
& "$env:LOCALAPPDATA\Programs\IslandBar\IslandBar.exe" --notify --icon "C:\Images\build.png" "Build terminé"
```

## Compiler depuis les sources

Il faut Windows 11 et le [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/LKDM7/IslandBar-Lite.git
cd IslandBar-Lite
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o app
.\app\IslandBar.exe
```

Pour vérifier la logique interne (0 = OK) :

```powershell
dotnet run --project tests; $LASTEXITCODE
```

### Créer l'installateur

Il faut [Inno Setup 6](https://jrsoftware.org/isinfo.php) en plus du SDK.

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -o dist
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\IslandBar.iss
```

Le résultat est `installer\Output\IslandBar-Lite-Setup.exe`.

### Lancer IslandBar Lite au démarrage de Windows

L'installateur le propose. Sans lui :

```powershell
$exe = (Resolve-Path .\app\IslandBar.exe).Path
$t = New-ScheduledTaskTrigger -AtLogOn -User ([Security.Principal.WindowsIdentity]::GetCurrent().Name); $t.Delay = 'PT10S'
Register-ScheduledTask -TaskName IslandBar -Force -Action (New-ScheduledTaskAction -Execute $exe) -Trigger $t -Settings (New-ScheduledTaskSettingsSet -ExecutionTimeLimit 0 -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries)
```

### Bannières Windows

Pour les applications cochées dans les réglages, IslandBar Lite coupe la bannière Windows tant qu'elle tourne, pour éviter une double notification. Elle la rétablit quand elle se ferme ou qu'on la désinstalle. Une bannière que tu avais déjà coupée dans Windows reste coupée.

## Connexion à Discord

Aucune connexion n'est nécessaire pour ouvrir le bon salon depuis une notification récente. Un clic rejoue le clic Windows sur la notification : Discord ouvre lui-même le salon, sans compte à connecter ni réglage. Discord ferme sa notification au bout de quelques secondes (encore valable à 11 s, plus à 20 s lors du test). Passé ce délai, le clic ouvre simplement Discord.

Pour retrouver le salon d'une notification plus ancienne, IslandBar Lite peut aussi utiliser l'API locale de Discord, car les notifications Windows ne contiennent pas l'identifiant du salon. Au premier lancement, Discord demande alors une autorisation à accepter une seule fois. Si tu la refuses, IslandBar Lite ne la redemande plus : supprime `%APPDATA%\IslandBar\discord.off` pour qu'elle la redemande au prochain lancement.

La connexion passe par l'application Discord définie par `ClientId` dans `DiscordRpc.cs`, en mode **Public Client**, avec la redirection `http://127.0.0.1`. Aucun secret n'est nécessaire.

Discord réserve cette API aux testeurs d'une application non approuvée. Elle reste facultative. Pour en profiter sur un autre compte, il faut soit être ajouté comme testeur, soit créer sa propre application et remplacer `ClientId`.

## Confidentialité

- Si le suivi Steam est actif, IslandBar lit le journal de téléchargement, la liste des bibliothèques et les fichiers de progression locaux de Steam. Les compteurs sont gardés en mémoire pendant le transfert. Le nom du jeu peut rester dans la notification de fin jusqu’à son effacement ou à la fermeture de l’application. Aucun identifiant de connexion n’est demandé et aucune donnée Steam n’est envoyée par IslandBar.

- Les notes sont stockées en texte brut dans `%APPDATA%\IslandBar\notes.txt` et les chemins des éléments épinglés dans `shelf.txt`, jusqu’à modification ou suppression. Masquer un module conserve ces données. Les vignettes des captures restent en mémoire pendant la session. IslandBar ne transmet ni les notes ni les captures à GitHub ou à Discord.

- Lite contacte `discord.com` pour la connexion Discord et GitHub pour les mises à jour et les jeux. Aucune notification ni aucun nom d’application ne leur est envoyé.
- À la première ouverture de **Jeux** de chaque session et lors d’une actualisation, Lite demande le catalogue à GitHub et récupère les vignettes qui manquent sur ce PC. Un clic sur une vignette ou sur **Mettre à jour** récupère uniquement le fichier du jeu choisi. Le catalogue, les vignettes et les jeux sont conservés dans `%LOCALAPPDATA%\IslandBar\LiteGames` jusqu’à leur remplacement ou leur suppression. Les niveaux, les grilles de sudoku en cours, les records et le nombre de parties terminées restent dans `settings.json` jusqu’à leur remplacement ou la suppression des réglages, même après le retrait d’un jeu. Les jetons et les autres parties en cours sont conservés en mémoire jusqu’à la fermeture de l’application ou au retrait du jeu. Aucune partie n’est envoyée à GitHub.
- Une mise à jour n'est installée qu'après un clic, et seulement si son empreinte SHA-256 correspond à celle publiée sur GitHub.
- IslandBar Lite n'ouvre jamais le micro ni la caméra : elle demande seulement à Windows quelles applications les utilisent. Elle ne reçoit ni son ni image, et n'enregistre rien de cet usage.
- Au clic sur la pochette, IslandBar Lite lit les titres des onglets du navigateur pour trouver celui qui joue. Ils ne sont ni enregistrés ni envoyés.
- Les notifications restent en mémoire et disparaissent à la fermeture de l'application. Seules celles des applications cochées s'affichent.
- La liste des applications vues et tes choix sont enregistrés dans `%APPDATA%\IslandBar\settings.json`.
- Le jeton est chiffré avec le compte Windows dans `%APPDATA%\IslandBar\discord.token`.
- La base de notifications de Windows est lue uniquement pour récupérer les photos de profil et l'étiquette qui permet de rejouer le clic. Seuls les fichiers locaux sont ouverts.

## Limites connues

- Chrome n'a qu'un volume pour tous ses onglets, donc le réglage les touche tous.
- La ligne de volume n'apparaît pas si l'application en lecture n'est pas reconnue, ce qui peut arriver avec Firefox ou certaines applications du Microsoft Store.
- La barre ne recouvre pas le plein écran exclusif. Pendant la lecture musicale, elle peut repasser devant un jeu en mode fenêtré, avec ou sans bordures.
- Il n'est pas possible de répondre à un message depuis la barre.
- La toute première notification d'une application s'affiche aussi dans Windows : IslandBar Lite ne coupe sa bannière qu'à partir de là.
- Si IslandBar Lite plante ou est arrêtée de force, les bannières Windows restent coupées jusqu'au prochain lancement suivi d'un « Quitter ».
- Hors Discord, le clic sur une notification ouvre l'application, pas le message précis.
- Rejouer le clic passe par un mécanisme interne de Discord, qu'une mise à jour de Discord pourrait changer. Le clic ouvrirait alors simplement Discord.
- Ouvrir soi-même une application du Microsoft Store n'efface pas toujours ses notifications de la barre. Appuie deux fois sur `Suppr` pour tout effacer.
- Changer la sortie audio passe par une interface Windows non documentée, qu'une mise à jour de Windows pourrait casser.
- Windows ne donne pas l'adresse du morceau : dans une application comme Spotify, le clic sur la pochette la ramène au premier plan sans ouvrir la fiche du morceau. Si le titre de l'onglet ne contient pas celui du morceau, seul le navigateur passe au premier plan.
- Un logiciel qui écoute le micro en arrière-plan, comme un enregistreur de clips, garde le point allumé et donc la barre visible.
- Un micro branché pendant que la barre tourne peut mettre jusqu'à une minute à être suivi.
- Sur les claviers où `AltGr` + la touche à gauche de `1` écrit un caractère, comme `\` sur un clavier espagnol, le raccourci de l'île capte cette combinaison.
- Le point caméra n'a pas encore été essayé avec une vraie webcam.
- Testée uniquement sur un PC sous Windows 11 (build 26200).

## Crédits et archives

> Application conçue et codée avec **Claude Opus 5.5** d'Anthropic, dans Claude Code. Logo dessiné avec Codex.

[Accueil de la version 1.7.0](https://github.com/LKDM7/IslandBar-Lite/blob/v1.10.0/assets/demo/home-170.png) · [Ancienne interface en GIF](https://github.com/LKDM7/IslandBar-Lite/blob/v1.10.0/assets/demo/demo-fr.gif)

## Licence

[MIT](LICENSE).
