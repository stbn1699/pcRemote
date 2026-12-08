# Consignes pour Claude

## À chaque nouvelle version : mettre à jour le site

Le site de présentation (`site/`, en ligne sur https://pcremote.ebasson.fr) doit suivre l'app.
Avant de créer le tag d'une version, reporter sur le site ce qui est visible pour l'utilisateur :

- **Nouvelle appli pilotable** (ex. VLC) :
  - copier son icône `src/PcRemote.Desktop/wwwroot/apps/<appli>.svg` dans `site/assets/apps/` ;
  - ajouter sa carte dans la section `#applis` de `site/index.html`, avec `style="--c:<couleur>"`
    (la couleur de l'appli dans `Apps/AppCatalog.cs` ; une couleur trop sombre comme le noir de TIDAL
    est remplacée par une teinte claire, sinon la carte ne se voit pas sur le fond sombre) ;
  - ajouter sa tuile dans le téléphone de l'en-tête (`.tiles`) si elle y a sa place
    (la grille fait 4 colonnes : passer à une deuxième ligne ou choisir les plus parlantes) ;
  - mettre à jour la balise `<meta name="description">` qui liste les applis.
- **Nouvelle fonction** (trackpad, recherche...) : une carte dans la section `#fonctions`.
- **Changement de sécurité** (association, mises à jour, réseau) : la section `#securite`.
  N'y écrire que ce que le code fait vraiment (par exemple, les échanges ne sont pas chiffrés).
- **Configuration requise** (version de Windows, d'Android) : la section `#telecharger`.

Vérifier le rendu en local (ordinateur et mobile) avant de pousser. Le site se publie tout seul
à chaque push sur `main` qui touche `site/` (`.github/workflows/site.yml`).
Le numéro de version et les liens de téléchargement se mettent à jour seuls : rien à changer pour eux.

Le site tutoie l'utilisateur.
