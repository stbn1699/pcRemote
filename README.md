# PC Remote

Utiliser son téléphone Android comme télécommande pour son PC Windows.

**Site et téléchargement : [pcremote.ebasson.fr](https://pcremote.ebasson.fr)**

- **Volume** : monter / baisser le son, avec une jauge qui s'affiche à l'écran du PC.
- **Changer de fenêtre** : le PC affiche une grille des fenêtres ouvertes (aperçus en direct) et le téléphone
  devient une croix directionnelle avec OK au centre pour choisir la fenêtre à mettre au premier plan.
- **Applications** : sous les boutons, une tuile par application. **YouTube** met au premier plan la fenêtre et l'onglet
  YouTube du navigateur (ou ouvre YouTube s'il n'est pas ouvert), puis affiche une télécommande à sa couleur :
  lecture/pause, ±5 s, vidéo précédente/suivante, volume du lecteur, plein écran, mode cinéma, sous-titres.
  Chaque action s'affiche sur le PC dans la jauge ronde, à la couleur de l'application.
  **Recherche** : on cherche une vidéo depuis le téléphone (le PC interroge YouTube et renvoie la liste) ;
  la vidéo touchée s'ouvre à la place de la page YouTube ouverte sur le PC.

## Principe

- **Le PC fait tout.** `PcRemote.exe` tourne sur le PC (fenêtre + icône près de l'horloge) et sert la télécommande sur le réseau local (port 8765).
- **L'app mobile s'installe une seule fois.** Elle scanne le QR code affiché par le PC, retient le PC, puis affiche la télécommande que le PC lui envoie :
  boutons, couleurs, police, écrans. Ajouter une fonction côté PC ne demande aucune mise à jour de l'app.
- **Association sécurisée.** Le QR code contient une clé propre au PC ; seuls les téléphones qui l'ont scanné peuvent le contrôler.
  « Nouveau code d'association » (menu ⋯ de la fenêtre) déconnecte tous les téléphones.

## Utilisation

1. Lancer `PcRemote.exe` sur le PC. Au premier lancement, autoriser l'accès réseau sur **réseau privé**.
   > **« Windows a protégé votre ordinateur » ?** C'est SmartScreen : il affiche ce message pour tout programme
   > téléchargé qui n'est pas signé par un certificat payant. Cliquer sur **Informations complémentaires**,
   > puis sur **Exécuter quand même**. Le message n'apparaît qu'une fois, et pas lors des mises à jour automatiques.
2. Installer `PcRemote.apk` sur le téléphone (une seule fois).
3. Téléphone sur la même box que le PC (le PC peut être en Ethernet ou en Wi-Fi) : ouvrir l'app et scanner le QR code.

Fermer la fenêtre ne coupe pas la télécommande : PC Remote reste près de l'horloge (clic droit → Quitter).

## Compiler

Prérequis : Windows, [.NET 10 SDK](https://dotnet.microsoft.com/download).

**App PC** (un seul `.exe` autonome) :

```powershell
dotnet publish src\PcRemote.Desktop -c Release -o publish
```

**App Android** (`.apk`) — une fois, installer les outils Android :

```powershell
dotnet workload install maui-android
dotnet build src\PcRemote.Mobile -t:InstallAndroidDependencies -f net10.0-android -p:AndroidSdkDirectory=$env:LOCALAPPDATA\Android\Sdk -p:JavaSdkDirectory=$env:LOCALAPPDATA\Android\jdk -p:AcceptAndroidSDKLicenses=True
```

puis :

```powershell
dotnet publish src\PcRemote.Mobile -c Release -f net10.0-android -o publish\android
```

Une apk compilée localement est signée avec la clé de debug du PC : pour distribuer l'app, utiliser les releases (voir ci-dessous).

## Releases et mises à jour

Pousser un tag de version crée automatiquement une release GitHub avec `PcRemote.exe` et `PcRemote.apk`
(workflow `.github/workflows/release.yml`) :

```powershell
git tag v1.2.3
git push origin v1.2.3
```

- **App PC** : au lancement (puis toutes les 6 h), elle compare sa version à la dernière release.
  Si elle est plus ancienne, un bandeau « Mettre à jour » apparaît : un clic télécharge le nouvel exe,
  vérifie son empreinte, le met à la place de l'ancien et relance PC Remote.
- **App Android** : au lancement (et via le menu ⋯), elle propose la nouvelle version, télécharge l'apk
  et ouvre l'installateur Android. La première fois, Android demande d'autoriser PC Remote à installer des applis.

### Signature de l'apk

Android n'accepte une mise à jour que si elle est signée avec la même clé que l'app installée.
Les releases sont signées avec une clé privée, fournie au workflow par deux secrets du dépôt
(*Settings → Secrets and variables → Actions*) :

- `ANDROID_KEYSTORE_BASE64` : le fichier keystore encodé en base64
- `ANDROID_KEYSTORE_PASSWORD` : son mot de passe (alias de la clé : `pcremote`)

Cette clé ne doit jamais être publiée ni perdue : sans elle, les téléphones devraient désinstaller l'app pour passer à une nouvelle version.

## Structure

```
src/PcRemote.Desktop/          App Windows (WPF + serveur local)
  MainWindow.xaml              Fenêtre : QR code, adresse, état
  VolumeOsd.xaml               Jauge ronde affichée en bas à droite de l'écran
  Remote/Screens.cs            Écrans envoyés au téléphone (accueil, croix du sélecteur de fenêtre)
  Remote/RemoteHub.cs          Téléphones connectés, écran courant et actions (Register)
  Remote/Ui.cs                 Briques d'interface : Screen, Group, Row, Button, DPad, Label, Apps, Tile
  Apps/                        Télécommandes d'applications (YouTube...) : couleur propre, onglet du navigateur, raccourcis clavier
  WindowSwitcher/              Sélecteur de fenêtre : liste des fenêtres, grille plein écran, activation
  Remote/RemoteServer.cs       Serveur HTTP + WebSocket
  Audio/SystemVolume.cs        Volume Windows (Core Audio)
  Settings/AppSettings.cs      Réglages (%APPDATA%\PcRemote\settings.json)
  Updates/Updater.cs           Vérification et installation des mises à jour (releases GitHub)
  wwwroot/index.html           Moteur d'affichage de la télécommande (chargé par l'app mobile)
  wwwroot/apps/                Icônes des applications (carrées, servies au téléphone)

src/PcRemote.Mobile/           App Android (.NET MAUI)
  Pages/WelcomePage.cs         Accueil quand aucun PC n'est associé
  Pages/ScanPage.cs            Scan du QR code
  Pages/RemotePage.cs          Télécommande (page fournie par le PC) + reconnexion
  Pages/UpdatePage.cs          Téléchargement et installation d'une nouvelle version
  Services/AppUpdater.cs       Vérification des mises à jour (releases GitHub)

site/                          Site de présentation, publié sur pcremote.ebasson.fr (GitHub Pages,
                               workflow .github/workflows/site.yml, à chaque push sur main qui touche site/)
```

## Protocole

QR code : `http://<ip-du-pc>:8765/#t=<clé>&n=<nom-du-pc>`

WebSocket `/ws?t=<clé>` (code de fermeture `4401` si la clé n'est pas valide) :

- PC → téléphone : `{"type":"render","screen":{...}}` (écran à afficher), `{"type":"state","values":{"volume":42}}`
- Téléphone → PC : `{"type":"action","action":"volume.up"}`

## Crédits

Police [Josefin Slab](https://fonts.google.com/specimen/Josefin+Slab) (Santiago Orozco), sous licence SIL Open Font License 1.1.
