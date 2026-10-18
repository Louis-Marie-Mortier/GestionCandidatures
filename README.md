# Prérequis

Ce programme est conçu pour fonctionner dans un environnement "mozilla firefox - windows - libreoffice"

# Gestion des candidatures depuis Firefox

Cette version ajoute **« Ajouter à mes candidatures »** au menu contextuel de Firefox. Après le clic, une fenêtre permet de confirmer ou de modifier le site d'emploi proposé, de choisir une entreprise connue ou d'en saisir une nouvelle, et de corriger l'intitulé du poste détecté dans la page. Le compagnon Windows enregistre ensuite le HTML dans un nouveau sous-dossier daté, y copie et instancie le modèle de lettre, et met à jour le registre central.

# installation

## Installation du compagnon Windows

Une seule configuration est nécessaire :

1. Ouvrez PowerShell dans le dossier du projet.
2. Lancez `powershell -ExecutionPolicy Bypass -File .\windows\install.ps1`.
3. Indiquez le dossier parent de vos candidatures et le chemin complet de votre modèle ODT, ou appuyez sur Entrée pour accepter les chemins proposés par défaut.

Le script compile et installe le compagnon C# dans `%APPDATA%\GestionCandidatures`, copie son script UNO et enregistre le compagnon dans le profil Firefox Windows. La personnalisation ODT nécessite LibreOffice installé avec son interpréteur Python UNO ; l'installateur le recherche dans les emplacements d'installation standard. Le compagnon s'appuie sur le compilateur C# de Windows PowerShell ; il ne nécessite ni SDK .NET, ni Node.js, ni droits administrateur. Relancez-le pour modifier les chemins configurés.

## Installation de l'extension

Pour l'essayer sans la signer, ouvrez `about:debugging#/runtime/this-firefox` dans Firefox, choisissez **Charger un module complémentaire temporaire…**, puis sélectionnez `extension\manifest.json`. Ce chargement temporaire ne survit pas au redémarrage de Firefox.

Pour une installation durable dans Firefox standard, l'extension doit être signée par Mozilla : Ouvrez le XPI signé trouvable dans la dernière Release qui ajoutera automatiquement l'extension.
Sinon, empaquetez le contenu du dossier `extension` en ZIP, soumettez-le sur [addons.mozilla.org](https://addons.mozilla.org/developers/) pour signature, puis installez le XPI signé. Conservez l'identifiant `gestioncandidatures@example.com` : le compagnon n'accepte que cet identifiant. Le chargement temporaire ci-dessus utilise déjà cet identifiant.

Le XPI signé est trouvable dans la dernière Release.

Une fois l'extension active, faites un clic droit sur la page et choisissez **Ajouter à mes candidatures**. La fenêtre propose le nom d'hôte de la page, ou le site précédemment associé à cette adresse. Pour le site d'emploi et l'entreprise, la liste contient les valeurs déjà enregistrées ; vous pouvez en choisir une ou saisir une nouvelle valeur. L'intitulé est recherché dans les données structurées de l'offre, le premier titre `h1`, les métadonnées puis le titre HTML de la page ; il est prérempli dans un champ modifiable. Le nom du dossier est également prérempli et peut être modifié ; il doit rester un nom de dossier simple (sans chemin). L'entreprise, l'intitulé et le nom du dossier sont obligatoires. Le bouton **Annuler** abandonne l'enregistrement.

Le fichier `candidatures.csv`, créé dans le dossier des candidatures, est la source de vérité : il contient une ligne par offre avec le dossier, la date, l'URL, le site d'emploi, l'entreprise et l'intitulé du poste. Il est encodé en UTF-8 avec BOM, utilise le séparateur `;` et peut être ouvert dans Excel ou LibreOffice. Les valeurs proposées dans le formulaire et la détection des doublons utilisent uniquement ce registre. Au prochain enregistrement, un ancien CSV à quatre ou cinq colonnes est automatiquement étendu au nouveau format. Les informations présentes uniquement dans les anciens fichiers `candidature.json` ne sont pas importées dans le CSV.

La copie ODT du modèle est personnalisée à l'enregistrement via l'API UNO de LibreOffice Writer : les champs placeholder natifs dont le texte est `Nom de l'entreprise` et `Intitulé de l'offre` sont remplacés par l'entreprise choisie et le titre du poste. Il faut créer de vrais champs placeholder dans Writer (Insertion > Champ > Plus de champs > Fonctions > Espace réservé) et saisir ces textes sans chevrons ; les chevrons visibles sont l'affichage du champ. Le document est ouvert, modifié puis enregistré par Writer lui-même ; le modèle original n'est pas modifié. D'autres champs pourront être ajoutés dans la table des remplacements du script UNO.

Chaque nouveau dossier contient également `candidature.json`, une copie de sauvegarde des informations principales. Ce fichier est écrit après la mise à jour du CSV et n'est pas lu par l'application. Si sa création échoue, l'erreur l'indique explicitement ; la candidature et son entrée CSV restent enregistrées. Si la même URL figure déjà dans le CSV, le programme ne crée pas de dossier et affiche **« Candidature déjà trouvée »**.

Pour supprimer la candidature ajoutée le plus récemment, lancez `powershell -ExecutionPolicy Bypass -File .\windows\remove-latest-application.ps1` depuis le dossier du projet. Le script se base sur la date du CSV, affiche le dossier, le site, l'intitulé et l'URL avant de demander de taper exactement `SUPPRIMER`, puis retire le dossier et son entrée du registre. Pour tester ou utiliser un autre répertoire, vous pouvez fournir `-ApplicationsDirectory "C:\chemin\des\candidatures"`.

Après une mise à jour du compagnon, fermez puis rouvrez Firefox pour qu'il relise son manifeste Native Messaging. Si Firefox signale une propriété `args` inattendue, relancez `windows\install.ps1` avec la version actuelle du projet : les versions récentes de Firefox n'acceptent plus cette propriété et l'installateur compile un exécutable compagnon sans arguments.

# Limites

- Le fichier HTML contient le DOM rendu de la page au moment du clic. Ce n'est pas une archive hors ligne : les images, feuilles de style ou autres ressources distantes ne sont pas copiées.
- Certaines pages internes de Firefox et certains documents protégés ne permettent pas l'extraction du HTML.
- L'association automatique d'un site connu se fonde sur l'hôte exact de l'URL ; si plusieurs noms ont été utilisés pour le même hôte, le formulaire propose plutôt le nom d'hôte.
- Pour modifier les chemins, relancez `windows\install.ps1`. Les dossiers déjà créés ne sont pas modifiés.
