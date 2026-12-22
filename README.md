<img src="assets/logo/logo-256.png" alt="Logo d'IslandBar Lite" width="96">

# IslandBar Lite

[English](README.en.md) | **Français**

Une barre minimale façon Dynamic Island pour Windows 11. Elle reste invisible tant qu'il n'y a rien à montrer, puis apparaît en haut de l'écran pour afficher ta musique, tes notifications et les applications qui utilisent ton micro ou ta caméra.

**[⬇ Télécharger IslandBar-Lite-Setup.exe](https://github.com/LKDM7/IslandBar-Lite/releases/latest/download/IslandBar-Lite-Setup.exe)**

## 1.10.0 · Étagère et Bloc-notes

Glisse des fichiers sur la barre, ouvre tes captures Windows ou écris une liste à cocher. Dans **Réglages → Modules**, tu peux masquer chaque onglet et retrouver la disposition précédente en désactivant les deux. [Voir les nouveautés et les correctifs](releases/v1.10.0.md).

## 1.9.0 · Lecteur et barre compacte

Clique dans un espace libre en haut du panneau pour le réduire. La barre accompagne les changements de titre et de pochette. La progression suit la vitesse de lecture et les transitions des notifications et des réglages sont plus fluides.

## 1.8.0 · Profils audio et animations

Dans **Mixeur**, règle le volume et le mode muet des applications, puis clique sur **+ Profil**. Donne un nom au profil et appuie sur Entrée. Un clic sur son nom applique les réglages aux applis présentes, identifiées par leur nom de processus. Les applis ouvertes plus tard restent inchangées jusqu’au prochain clic. Le volume général et le périphérique de sortie restent inchangés. Pour actualiser un profil, réutilise son nom et confirme le remplacement. Deux clics sur **×** le suppriment.

L’animation de la barre suit le temps écoulé entre les images. Les transitions respectent la désactivation des animations de Windows et le réglage **Animations** du Studio.

## 1.7.0 · Studio

Dans **Réglages → Apparence et raccourcis**, choisis une teinte ou la couleur de la pochette, active le verre dépoli et règle l’opacité, les coins et les animations. Tu peux aussi afficher la barre sur tous les écrans ou la réduire jusqu’au survol. Le raccourci global et les touches de lecture se règlent séparément. Sur la barre fermée, la molette règle le volume, Maj + molette change de piste et le clic central lance ou suspend la lecture.

<img src="assets/demo/home-170.png" alt="IslandBar 1.7.0" width="420">

<details><summary>Ancienne interface</summary>

<img src="assets/demo/demo-fr.gif" alt="Démonstration : la barre affiche une musique, une notification Discord, le panneau complet, les réglages puis le point du micro" width="420">

</details>

> Application conçue et codée avec **Claude Opus 5.5** d'Anthropic, dans Claude Code. Logo dessiné avec Codex.

## Ce qu'elle fait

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
- **Ne pas déranger :** pendant un jeu, une vidéo ou une présentation en plein écran, ou à la demande depuis les réglages, les notifications ne s'affichent plus. Elles sont gardées et reviennent dans le badge à la fin. Pour les garder pendant les jeux, décoche « En plein écran » dans Réglages › Ne pas déranger.
- **Choix de l'écran :** avec plusieurs écrans, les réglages permettent de choisir celui où s'affiche la barre.
- **Barre déplaçable :** maintiens le clic sur la barre, ou sur le fond du panneau, puis fais-la glisser. Sa place est gardée, et dans la moitié basse de l'écran le panneau s'ouvre vers le haut. Posée contre le bord gauche ou droit, elle se met debout (ou reste horizontale avec le réglage « Barre horizontale sur les côtés »), et la bulle comme le panneau s'ouvrent vers l'intérieur, à la hauteur où tu l'as lâchée. Pour la remettre en haut au centre, repose-la près de cet endroit ou choisis son écran dans les réglages.
- **Mises à jour :** IslandBar Lite cherche les nouvelles versions dans les Releases et le signale par une notification. Un clic l'installe et la relance. Pour chercher tout de suite : Réglages › Rechercher une mise à jour.
- **Discrétion :** sans rien à afficher, la barre est invisible et les clics passent au travers. Elle ne vole jamais le focus, sauf quand tu l'ouvres.
- **Langues :** l'interface est en français si Windows est en français, en anglais sinon.

## Raccourcis

`Ctrl + Alt + ²` ouvre ou ferme le panneau. La touche est celle à gauche de `1`, quelle que soit la disposition du clavier.

| Touche | Action |
|---|---|
| `Tab` / `Maj + Tab` | Onglet suivant / précédent |
| `Espace` | Lecture / pause |
| `←` `→` | Piste précédente / suivante |
| `↑` `↓` | Volume de l'application, par pas de 5 % |
| `S` | Dérouler la liste des sorties audio |
| `Entrée` | Ouvrir la notification la plus récente depuis l’accueil |
| `Suppr` | Effacer les notifications depuis l’accueil |
| `Échap` | Fermer le panneau |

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

## Installation

Télécharge [`IslandBar-Lite-Setup.exe`](https://github.com/LKDM7/IslandBar-Lite/releases/latest/download/IslandBar-Lite-Setup.exe) depuis les [Releases](https://github.com/LKDM7/IslandBar-Lite/releases), puis lance-le. Il faut seulement Windows 11 (x64) : .NET est inclus et aucun droit administrateur n'est demandé.

L'installateur n'est pas signé. Si Windows SmartScreen s'affiche, clique sur **Informations complémentaires**, puis sur **Exécuter quand même**.

L'assistant propose de lancer IslandBar Lite au démarrage de Windows. La désinstallation se fait depuis Paramètres › Applications et efface aussi le jeton Discord.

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

- Les notes sont stockées en texte brut dans `%APPDATA%\IslandBar\notes.txt` et les chemins des éléments épinglés dans `shelf.txt`, jusqu’à modification ou suppression. Masquer un module conserve ces données. Les vignettes des captures restent en mémoire pendant la session. IslandBar ne transmet ni les notes ni les captures à GitHub ou à Discord.

- Seuls deux services sont contactés : `discord.com`, pour obtenir et renouveler le jeton de connexion, et GitHub, pour chercher les mises à jour toutes les 6 heures et les télécharger. Aucune notification ni aucun nom d'application ne leur est envoyé.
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
- Ouvrir soi-même une application du Microsoft Store n'efface pas toujours ses notifications de la barre : `Suppr` les retire.
- Changer la sortie audio passe par une interface Windows non documentée, qu'une mise à jour de Windows pourrait casser.
- Windows ne donne pas l'adresse du morceau : dans une application comme Spotify, le clic sur la pochette la ramène au premier plan sans ouvrir la fiche du morceau. Si le titre de l'onglet ne contient pas celui du morceau, seul le navigateur passe au premier plan.
- Un logiciel qui écoute le micro en arrière-plan, comme un enregistreur de clips, garde le point allumé et donc la barre visible.
- Un micro branché pendant que la barre tourne peut mettre jusqu'à une minute à être suivi.
- Sur les claviers où `AltGr` + la touche à gauche de `1` écrit un caractère, comme `\` sur un clavier espagnol, le raccourci de l'île capte cette combinaison.
- Le point caméra n'a pas encore été essayé avec une vraie webcam.
- Testée uniquement sur un PC sous Windows 11 (build 26200).

## Licence

[MIT](LICENSE).
