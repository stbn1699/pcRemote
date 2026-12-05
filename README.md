# PC Remote

Utiliser son téléphone Android comme télécommande pour son PC Windows.
Pour l'instant : monter / baisser le son, avec une jauge qui s'affiche à l'écran du PC.

## Principe

- **Le PC fait tout.** `PcRemote.exe` tourne sur le PC (fenêtre + icône près de l'horloge) et sert la télécommande sur le réseau local (port 8765).
- **L'app mobile s'installe une seule fois.** Elle scanne le QR code affiché par le PC, retient le PC, puis affiche la télécommande que le PC lui envoie :
  boutons, couleurs, police, écrans. Ajouter une fonction côté PC ne demande aucune mise à jour de l'app.
- **Association sécurisée.** Le QR code contient une clé propre au PC ; seuls les téléphones qui l'ont scanné peuvent le contrôler.
  « Nouveau code d'association » (menu ⋯ de la fenêtre) déconnecte tous les téléphones.

## Utilisation

1. Lancer `PcRemote.exe` sur le PC. Au premier lancement, autoriser l'accès réseau sur **réseau privé**.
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

L'apk est signée avec la clé de debug du PC qui la compile. Pour mettre à jour l'app sans la désinstaller, recompiler depuis le même PC.

## Structure

```
src/PcRemote.Desktop/          App Windows (WPF + serveur local)
  MainWindow.xaml              Fenêtre : QR code, adresse, état
  VolumeOsd.xaml               Jauge ronde affichée en bas à droite de l'écran
  Remote/RemoteHub.cs          Écran envoyé au téléphone (HomeScreen) et actions (volume.up, volume.down)
  Remote/Ui.cs                 Briques d'interface : Screen, Group, Row, Button, Label
  Remote/RemoteServer.cs       Serveur HTTP + WebSocket
  Audio/SystemVolume.cs        Volume Windows (Core Audio)
  Settings/AppSettings.cs      Réglages (%APPDATA%\PcRemote\settings.json)
  wwwroot/index.html           Moteur d'affichage de la télécommande (chargé par l'app mobile)

src/PcRemote.Mobile/           App Android (.NET MAUI)
  Pages/WelcomePage.cs         Accueil quand aucun PC n'est associé
  Pages/ScanPage.cs            Scan du QR code
  Pages/RemotePage.cs          Télécommande (page fournie par le PC) + reconnexion
```

## Protocole

QR code : `http://<ip-du-pc>:8765/#t=<clé>&n=<nom-du-pc>`

WebSocket `/ws?t=<clé>` (code de fermeture `4401` si la clé n'est pas valide) :

- PC → téléphone : `{"type":"render","screen":{...}}` (écran à afficher), `{"type":"state","values":{"volume":42}}`
- Téléphone → PC : `{"type":"action","action":"volume.up"}`

## Crédits

Police [Josefin Slab](https://fonts.google.com/specimen/Josefin+Slab) (Santiago Orozco), sous licence SIL Open Font License 1.1.
