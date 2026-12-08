# Applications à piloter

Toutes les applis, sites et fonctions qui pourraient avoir leur télécommande dans PC Remote.

## Légende

**Pilotage** — comment PC Remote peut agir sur l'appli :

| Code | Moyen | Conséquence |
| --- | --- | --- |
| **M** | Commandes multimédia de Windows (comme TIDAL) | Marche en arrière-plan, donne pochette et progression. Valable pour toute appli ou onglet de navigateur qui apparaît dans le panneau média de Windows. |
| **C** | Raccourcis clavier (comme YouTube) | L'appli ou l'onglet doit passer au premier plan. |
| **A** | API ou contrôle à distance prévu par l'appli | Le plus complet, souvent sans focus. |
| **L** | Lien de lancement (`spotify:`, `steam://`…) | Ouvre un titre, un film, un jeu. |

**Recherche** depuis le téléphone : ✓ sans clé · 🔑 avec une clé · ✗ pas d'API · ~ possible mais incertain.

**État** : ✅ fait · ⬜ à faire.

> Les API et liens de lancement sont notés de mémoire : à vérifier au moment de faire chaque appli.

## 🎵 Musique en streaming

| État | Appli | Pilotage | Recherche | Notes |
| --- | --- | --- | --- | --- |
| ✅ | TIDAL | M, L | 🔑 | Clé développeur gratuite (developer.tidal.com) |
| ✅ | Spotify | M, C, L | 🔑 | API Web gratuite pour la recherche ; lancement par `spotify:track:…`. Piloter la lecture par l'API demande Premium. |
| ✅ | Deezer | M, L | ✓ | API de recherche publique sans clé (api.deezer.com) ; lancement par `deezer://www.deezer.com/track/…` |
| ⬜ | Apple Music | M | ✓ | API iTunes Search sans clé |
| ⬜ | Amazon Music | M, C | ✗ | |
| ⬜ | YouTube Music | M, C | ✓ | Même principe de recherche que YouTube |
| ⬜ | SoundCloud | M, C | 🔑 | Nouvelles clés d'API difficiles à obtenir |
| ⬜ | Qobuz | M | 🔑 | |
| ⬜ | Bandcamp | M, C | ~ | |
| ⬜ | Mixcloud | M, C | ✓ | |
| ⬜ | Audiomack | M, C | ~ | |
| ⬜ | Napster | M | 🔑 | |

## 💿 Lecteurs de musique sur le PC

| État | Appli | Pilotage | Notes |
| --- | --- | --- | --- |
| ⬜ | foobar2000 | M, A | Composant de contrôle web (beefweb) : bibliothèque, file d'attente |
| ⬜ | MusicBee | M, A | Plugin de contrôle à distance |
| ⬜ | AIMP | M, A | |
| ⬜ | Winamp | M | |
| ⬜ | Lecteur multimédia Windows | M | |
| ⬜ | iTunes | M, A | |
| ⬜ | Plexamp | M, A | API Plex |

## 📻 Radio, podcasts, livres audio

| État | Appli | Pilotage | Recherche | Notes |
| --- | --- | --- | --- | --- |
| ⬜ | Radio France (Inter, FIP, Culture, Mouv'…) | M, C | ✓ | Un bouton par station |
| ⬜ | radio.garden | M, C | ✓ | |
| ⬜ | TuneIn | M, C | ~ | |
| ⬜ | Pocket Casts (web) | M, C | 🔑 | |
| ⬜ | Apple Podcasts | M | ✓ | |
| ⬜ | Audible (web) | M, C | ✗ | Reculer de 30 s, chapitres |

## 🎬 Vidéo à la demande

| État | Appli | Pilotage | Recherche | Notes |
| --- | --- | --- | --- | --- |
| ⬜ | Netflix | M, C, L | ✗ | Espace, flèches, F, « passer le générique » ; lancement par `netflix.com/watch/ID` |
| ⬜ | Prime Video | M, C | ✗ | |
| ⬜ | Disney+ | M, C | ✗ | |
| ⬜ | myCANAL / Canal+ | M, C | ✗ | |
| ⬜ | Max | M, C | ✗ | |
| ⬜ | Apple TV+ | M, C | ✗ | |
| ⬜ | Paramount+ | M, C | ✗ | |
| ⬜ | Crunchyroll | M, C | ✗ | |
| ⬜ | ADN (Anime Digital Network) | M, C | ✗ | |
| ⬜ | france.tv | M, C | ~ | Direct et replay |
| ⬜ | arte.tv | M, C | ✓ | API publique |
| ⬜ | TF1+ | M, C | ✗ | |
| ⬜ | M6+ | M, C | ✗ | |
| ⬜ | Molotov | M, C | ✗ | Chaînes TV : chaîne + / − |
| ⬜ | Pluto TV | M, C | ✗ | |
| ⬜ | Rakuten TV | M, C | ✗ | |
| ⬜ | MUBI | M, C | ✗ | |

Idée : une recherche commune par TMDB (gratuit avec clé) pour savoir sur quelle plateforme est un film.

## 📺 Vidéo en ligne et réseaux sociaux

| État | Appli | Pilotage | Recherche | Notes |
| --- | --- | --- | --- | --- |
| ✅ | YouTube | C | ✓ | |
| ⬜ | Twitch | M, C | 🔑 | Chaînes suivies en direct, chat, qualité |
| ⬜ | Dailymotion | M, C | ✓ | API publique sans clé |
| ⬜ | Vimeo | M, C | 🔑 | |
| ⬜ | TikTok (web) | C | ✗ | ↑ / ↓ vidéo suivante, like |
| ⬜ | Instagram Reels (web) | C | ✗ | Idem |
| ⬜ | Facebook Watch | C | ✗ | |
| ⬜ | Kick | M, C | ~ | |
| ⬜ | PeerTube | M, C | ✓ | |

## 🎞️ Lecteurs vidéo et médiathèques

| État | Appli | Pilotage | Notes |
| --- | --- | --- | --- |
| ✅ | VLC | M, A | Interface HTTP intégrée (instance lancée par PC Remote) ; explorateur fichier / dossier / disque sur le téléphone, écran vidéo, audio, image ou DVD selon ce qui est lu |
| ⬜ | MPC-HC / MPC-BE | M, A | Interface web intégrée |
| ⬜ | mpv | A | |
| ⬜ | PotPlayer | M, C | |
| ⬜ | Kodi | A | API JSON-RPC complète : navigation à la croix, bibliothèque |
| ⬜ | Plex | M, A | |
| ⬜ | Jellyfin | M, A | API libre : bibliothèque, reprendre, épisode suivant |
| ⬜ | Emby | M, A | |
| ⬜ | Stremio | M, C | |
| ⬜ | Films et TV (Windows) | M | |

## 🎮 Jeux et streaming

| État | Appli | Pilotage | Notes |
| --- | --- | --- | --- |
| ⬜ | OBS Studio | A | WebSocket intégré : scènes, live, enregistrement, micro, replay |
| ⬜ | Discord | C, A | Couper le micro, couper le son, quitter le vocal |
| ⬜ | Steam | C, L | Lancer un jeu (`steam://`), Big Picture, captures |
| ⬜ | Playnite | A | Lancer n'importe quel jeu de la bibliothèque |
| ⬜ | GOG Galaxy | L | Lancer un jeu |
| ⬜ | Xbox Game Bar | C | Capturer les 30 dernières secondes, capture d'écran, enregistrer |
| ⬜ | NVIDIA App | C | Instant replay, enregistrement, overlay |

## 💬 Visio et appels

| État | Appli | Pilotage | Notes |
| --- | --- | --- | --- |
| ⬜ | Teams | C | Micro, caméra, lever la main, raccrocher |
| ⬜ | Zoom | C | Idem |
| ⬜ | Google Meet | C | Idem |
| ⬜ | Slack (huddle) | C | |

## 📊 Présentations et lecture

| État | Appli | Pilotage | Notes |
| --- | --- | --- | --- |
| ⬜ | PowerPoint | C | Diapo suivante / précédente, écran noir, minuteur ; notes du présentateur sur le téléphone avec un add-in |
| ⬜ | Google Slides | C | |
| ⬜ | Lecteur PDF / Edge PDF | C | Pages, zoom |
| ⬜ | Liseuses BD (CDisplayEx…) | C | Page suivante |

## 🎛️ Création (musique, vidéo, photo)

| État | Appli | Pilotage | Notes |
| --- | --- | --- | --- |
| ⬜ | REAPER | A | OSC et web remote intégrés : transport, enregistrement, marqueurs, mixeur |
| ⬜ | DaVinci Resolve | C | J / K / L, images ± 1, marqueurs |
| ⬜ | Guitar Pro | C | Lecture, tempo, boucle, mesure suivante |
| ⬜ | BIAS FX / Archetype | C, MIDI | Changer de preset |
| ⬜ | Lightroom | C | Photo suivante, note, choisir / rejeter |
| ⬜ | Photoshop | C | Annuler, zoom, changer d'outil |

## 🌐 Navigateur (n'importe quel site)

| État | Fonction | Pilotage |
| --- | --- | --- |
| ⬜ | Onglet suivant / précédent, fermer, rouvrir | C |
| ⬜ | Retour, actualiser | C |
| ⬜ | Zoom, plein écran, image dans l'image (PiP) | C |
| ⬜ | Saisir une adresse ou une recherche depuis le téléphone | C |
| ⬜ | Taper du texte depuis le téléphone (utile partout) | C |

## 🖥️ Le PC lui-même

| État | Fonction | Notes |
| --- | --- | --- |
| ✅ | Volume général | |
| ✅ | Changer de fenêtre | |
| ✅ | Trackpad | |
| ⬜ | Sortie audio (casque ↔ enceintes) | |
| ⬜ | Couper le micro | |
| ⬜ | Luminosité, éclairage nocturne | |
| ⬜ | Verrouiller, mettre en veille, éteindre | |
| ⬜ | Minuteur de mise en veille | « Éteindre dans 30 min » pour s'endormir sur un film |
| ⬜ | Éteindre l'écran, changer d'écran principal | |

## Priorités proposées

1. **Télécommande « Média » générique** : pilote ce qui joue (toute appli **M**) avec pochette et progression. Tout existe déjà grâce à TIDAL ; couvre d'un coup Spotify, Deezer, Netflix web, Twitch…
2. **Spotify** et **Deezer** avec recherche (Deezer sans clé).
3. **Netflix / Prime Video / Disney+** : une télécommande « streaming vidéo » commune par raccourcis clavier.
4. **VLC** et **OBS** : vraie API.
5. **PC** : sortie audio, micro, minuteur de veille.
