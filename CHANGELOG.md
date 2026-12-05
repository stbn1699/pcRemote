# Changelog

Toutes les nouveautés de PC Remote, version par version.
L'app PC et l'app Android se mettent à jour d'elles-mêmes quand une nouvelle version sort.

## 1.5.0 — Toujours prêt

### 🚀 Lancement avec Windows

- PC Remote démarre tout seul à l'ouverture de la session, discrètement près de l'horloge : le téléphone peut s'y connecter sans rien lancer.
- Option **Lancer au démarrage de Windows** dans le menu ⋯ pour le couper (activée par défaut).

### 🧪 Version de développement séparée

Une version compilée sur place (version de dev) peut maintenant tourner **en même temps** que la version officielle, sans la gêner :

| | Officielle | Dev |
| --- | --- | --- |
| Port | 8765 | 8766 |
| Réglages et code d'association | `%APPDATA%\PcRemote` | `%APPDATA%\PcRemote.Dev` |
| Nom | PC Remote | PC Remote (dev), badge **DEV** |
| Lancement avec Windows, mises à jour | oui | non |

> Pour essayer la version de dev avec le téléphone, scanne son QR code avec l'appareil photo : la télécommande s'ouvre dans le navigateur et l'app reste associée à la version officielle.

## 1.4.0 — Trackpad

### 🖱️ Le téléphone devient un trackpad

Un nouveau bouton **Trackpad** sur l'accueil transforme le téléphone en pavé tactile pour piloter la souris du PC.

**Sur le grand pavé**

| Geste | Effet |
| --- | --- |
| Toucher une fois | Clic gauche |
| Glisser | Déplace la souris (plus le doigt va vite, plus le curseur va loin) |
| Toucher deux fois rapidement | Double-clic |
| Toucher, puis appuyer de nouveau en glissant | Glisser-déposer, sélection de texte (le pavé s'illumine) |
| Toucher à deux doigts | Clic droit |
| Glisser à deux doigts | Défilement |

**En dessous, une barre en forme de souris**

- **Gauche** et **Droit** : restent enfoncés tant que le doigt est dessus. On peut donc maintenir *Gauche* et déplacer le curseur avec l'autre main sur le pavé.
- **Molette tactile** au milieu :
  - glisser le pouce pour faire défiler la page ;
  - toucher en haut ou en bas pour avancer d'un cran, et rester appuyé pour défiler en continu ;
  - toucher au centre pour le clic central.

### 🛡️ Sûr

- Aucun bouton ne reste bloqué : si le téléphone se déconnecte, change d'écran ou passe en arrière-plan, le PC relâche les boutons enfoncés.
- Les mouvements passent par un canal léger, qui ne renvoie rien au téléphone à chaque déplacement.

> L'écran du trackpad est fourni par le PC : il suffit de mettre à jour l'app Windows.

## 1.3.0 — Recherche YouTube

- Barre **Rechercher sur YouTube** sur la télécommande : un panneau plein écran sur le téléphone, avec la liste des vidéos (miniature, durée ou EN DIRECT, chaîne, vues, date).
- La recherche est faite par le PC et réservée aux téléphones associés.
- La vidéo touchée s'ouvre dans l'onglet YouTube du PC, ou dans un nouvel onglet si YouTube n'est pas ouvert.

## 1.2.0 — Télécommande YouTube et Applications

- Zone **Applications** sur l'accueil, avec une tuile par application.
- Tuile **YouTube** : met au premier plan la fenêtre et l'onglet YouTube du navigateur, même réduit ou en arrière-plan, ou ouvre YouTube.
- Télécommande YouTube : lecture/pause, ±5 s, vidéo précédente/suivante, volume du lecteur, plein écran, mode cinéma, sous-titres.
- Chaque application a sa couleur, reprise par sa télécommande et par la jauge affichée sur le PC.

## 1.1.0 — Changer de fenêtre

- **Changer de fenêtre** affiche sur le PC une grille des fenêtres ouvertes, avec leurs aperçus en direct.
- Le téléphone devient une croix directionnelle : **OK** met la fenêtre choisie au premier plan, **Annuler** ferme la grille.

## 1.0.0 — Première version

- App Windows : QR code d'association, icône près de l'horloge, jauge de volume à l'écran.
- App Android : scan du QR code, reconnexion automatique.
- Télécommande décrite par le PC : l'app du téléphone n'a pas besoin de mise à jour pour les nouveaux écrans.
- Mises à jour automatiques de l'app PC et de l'app Android depuis les releases GitHub.
