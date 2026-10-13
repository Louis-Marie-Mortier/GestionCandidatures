# Gestion des candidatures depuis Firefox

Cette première version ajoute **« Ajouter à mes candidatures »** au menu contextuel de Firefox. Le compagnon Windows enregistre le HTML du document affiché dans un nouveau sous-dossier daté, copie le modèle de lettre dans ce dossier et ouvre cette copie avec l'application associée aux fichiers `.odt`.

## Installation du compagnon Windows

Une seule configuration est nécessaire :

1. Ouvrez PowerShell dans le dossier du projet.
2. Lancez `powershell -ExecutionPolicy Bypass -File .\windows\install.ps1`.
3. Indiquez le dossier parent de vos candidatures et le chemin complet de votre modèle ODT, ou appuyez sur Entrée pour accepter les chemins proposés par défaut.

Le script installe le compagnon dans `%APPDATA%\GestionCandidatures` et l'enregistre dans le profil Firefox Windows. Il n'a besoin ni de .NET, ni de Node.js, ni de droits administrateur.

## Installation de l'extension

Pour l'essayer sans la signer, ouvrez `about:debugging#/runtime/this-firefox` dans Firefox, choisissez **Charger un module complémentaire temporaire…**, puis sélectionnez `extension\manifest.json`. Ce chargement temporaire ne survit pas au redémarrage de Firefox.

Pour une installation durable dans Firefox standard, l'extension doit être signée par Mozilla : empaquetez le contenu du dossier `extension` en XPI, soumettez-le sur [addons.mozilla.org](https://addons.mozilla.org/developers/) pour signature, puis installez le XPI signé. Conservez l'identifiant `gestioncandidatures@example.com` : le compagnon n'accepte que cet identifiant. Le chargement temporaire ci-dessus utilise déjà cet identifiant.

Une fois l'extension active, faites un clic droit sur la page et choisissez **Ajouter à mes candidatures**. Une notification confirme la réussite ou décrit l'erreur.

## Limites

- Le fichier HTML contient le DOM rendu de la page au moment du clic. Ce n'est pas une archive hors ligne : les images, feuilles de style ou autres ressources distantes ne sont pas copiées.
- Certaines pages internes de Firefox et certains documents protégés ne permettent pas l'extraction du HTML.
- Le menu de Firefox est disponible après installation et configuration initiales ; il ne demande aucune sélection ou confirmation supplémentaire par candidature.
- Pour modifier les chemins, relancez `windows\install.ps1`. Les candidatures déjà créées ne sont pas modifiées.
