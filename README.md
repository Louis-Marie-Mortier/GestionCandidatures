# Gerez vos candidatures en quelques clics

## Prérequis

Ce programme est conçu pour fonctionner dans un environnement "mozilla firefox - windows - libreoffice"

## Installation

Il vous suffira de télécharger et lancer l'executable présent dans la dernière release

## Utilité du programme

### Gestion des candidatures depuis Firefox

Cette version ajoute **« Ajouter à mes candidatures »** au menu contextuel de Firefox. Après le clic, une fenêtre permet de confirmer ou de modifier les propriétés de l'offre d'emploi en question, comme le site d'emploi, l'entreprise, l'intitulé du poste, ... Le programme essaie d'en déterminer certaines par avance suivant ce qu'il lit sur la page et les valeurs qu'il a déjà rencontrées, tout en laissant à l'utilisateur les modifier. Le compagnon Windows enregistre ensuite le HTML dans un nouveau sous-dossier daté, y copie et instancie un modèle de lettre instancié avec les propriétés de l'offre, et met à jour un registre central en csv.

## Limites

- Le programme ne supporte pas un registre central avec des données partielles et n'est pas prévu pour être modifié en dehors du programme.
- Le fichier HTML contient le DOM rendu de la page au moment du clic. Ce n'est pas une archive hors ligne : les images, feuilles de style ou autres ressources distantes ne sont pas copiées.
- Certaines pages internes de Firefox et certains documents protégés ne permettent pas l'extraction du HTML.
- Pour modifier les chemins configurés, relancez l'installateur et sélectionnez les nouveaux chemins. Les candidatures déjà enregistrées ne sont pas déplacées.

## Contribuer

### Environnement de travail

En plus de Firefox et LibreOffice, vous aurez besoin de :

- Visual Studio 2022 Community Edition avec le workload **.NET desktop development** et le composant **.NET Framework 4.8 targeting pack**.
- Inno Setup 6.2.0 ou plus récent.

### Installation du compagnon Windows

Pour construire l'installateur, compilez `windows\install.iss` avec Inno Setup (par exemple `ISCC.exe .\windows\install.iss`). Le préprocesseur Inno lance automatiquement `windows\precompilation.ps1` pour compiler le compagnon C# ; l'exécutable généré dans `windows\build` est ensuite intégré à l'installateur. Il n'est pas nécessaire de distribuer les sources C# ou PowerShell aux utilisateurs.

L'assistant permet de choisir les langues (détectées à partir des sous-dossiers de `windows\Lettres_de_motivations-generiques`), le dossier parent des candidatures et le dossier des lettres actives. Pour chaque langue, il propose de conserver les lettres existantes, de les remplacer (elles sont alors archivées dans un sous-dossier `Archive-*`) ou d'en ajouter sans écraser les fichiers existants. Si aucune lettre n'existe pour une langue, il propose d'en créer. Les choix de conservation vérifient les trois champs utilisés lors de l'enregistrement d'une candidature et demandent confirmation si certains manquent. Le prénom et le nom ne sont demandés que si une création, un remplacement ou un ajout est prévu ; les lettres sont alors nommées avec `Nom_Prenom` et ces champs sont pré-instanciés. Les modèles génériques sont installés sous `{app}\LettresGeneriques`, à l'écart des lettres actives.

L'installation place le compagnon dans `%APPDATA%\GestionCandidatures`, copie le script UNO et enregistre le compagnon auprès de Firefox. À la fin, l'installateur ouvre le XPI pour permettre l'installation de l'extension. La personnalisation ODT nécessite LibreOffice installé avec son interpréteur Python UNO ; l'installateur vérifie sa présence dans les emplacements standard et dans `PATH`. La compilation et l'installation ne nécessitent ni SDK .NET, ni Node.js, ni droits administrateur.

Si la tâche de pré-instanciation est sélectionnée, l'installateur ouvre le formulaire d'informations personnelles et attend sa fermeture. Le bouton de pré-instanciation traite tous les modèles ODT génériques installés sous `{app}\LettresGeneriques`, sans modifier les originaux. Les copies personnalisées sont placées dans le sous-dossier de culture correspondant de `letterTemplatesDirectory`, nommées `nom-du-modele-Nom_Prenom.odt` ; un suffixe numérique est ajouté si le fichier existe déjà. Prénom et nom sont requis ; adresse, code postal, ville, téléphone et adresse électronique restent facultatifs.

Le formulaire d'informations personnelles préremplit le prénom avec le nom de la session Windows, que l'utilisateur peut modifier. Il permet d'enregistrer aussi l'adresse, le code postal, la ville, le téléphone et l'adresse électronique ; ces champs sont facultatifs. Les cultures proposées viennent des sous-dossiers contenant des lettres ODT du dossier configuré. Une culture unique est sélectionnée automatiquement ; le choix n'est affiché que si plusieurs cultures sont disponibles, et `fr-FR` sert de repli si aucune n'est détectée. Le pays est déduit de la culture choisie, tandis que le téléphone est conservé exactement comme saisi.

### Installation de l'extension

Pour l'essayer sans la signer, ouvrez `about:debugging#/runtime/this-firefox` dans Firefox, choisissez **Charger un module complémentaire temporaire…**, puis sélectionnez `extension\manifest.json`. Ce chargement temporaire ne survit pas au redémarrage de Firefox.

Pour une installation durable dans Firefox standard, l'extension doit être signée par Mozilla : Ouvrez le XPI signé trouvable dans la dernière Release qui ajoutera automatiquement l'extension.
Sinon, empaquetez le contenu du dossier `extension` en ZIP, soumettez-le sur [addons.mozilla.org](https://addons.mozilla.org/developers/) pour signature, puis installez le XPI signé. Conservez l'identifiant `gestioncandidatures@example.com` : le compagnon n'accepte que cet identifiant. Le chargement temporaire ci-dessus utilise déjà cet identifiant.

Le XPI signé est trouvable dans la dernière Release.

Une fois l'extension active, faites un clic droit sur la page et choisissez **Ajouter à mes candidatures**. La fenêtre propose le nom d'hôte de la page, ou le site précédemment associé à cette adresse. Pour le site d'emploi et l'entreprise, la liste contient les valeurs déjà enregistrées ; vous pouvez en choisir une ou saisir une nouvelle valeur. L'intitulé est recherché dans les données structurées de l'offre, le premier titre `h1`, les métadonnées puis le titre HTML de la page ; il est prérempli dans un champ modifiable. Le nom du dossier est également prérempli et peut être modifié ; il doit rester un nom de dossier simple (sans chemin). L'entreprise, l'intitulé et le nom du dossier sont obligatoires. Le bouton **Annuler** abandonne l'enregistrement.

Le fichier `candidatures.csv`, créé dans le dossier des candidatures, est la source de vérité : il contient une ligne par offre avec le dossier, la date, l'URL, le site d'emploi, l'entreprise et l'intitulé du poste. Il est encodé en UTF-8 avec BOM, utilise le séparateur `;` et peut être ouvert dans Excel ou LibreOffice. Les valeurs proposées dans le formulaire et la détection des doublons utilisent uniquement ce registre. Au prochain enregistrement, un ancien CSV à quatre ou cinq colonnes est automatiquement étendu au nouveau format. Les informations présentes uniquement dans les anciens fichiers `candidature.json` ne sont pas importées dans le CSV.

La copie ODT du modèle est personnalisée à l'enregistrement via l'API UNO de LibreOffice Writer : les champs placeholder natifs dont le texte est `Nom de l'entreprise`, `Lieu de l'entreprise` et `Intitulé de l'offre` sont remplacés par les informations de la candidature. Les champs absents sont comptés et signalés sans interrompre l'enregistrement. Il faut créer de vrais champs placeholder dans Writer (Insertion > Champ > Plus de champs > Fonctions > Espace réservé) et saisir ces textes sans chevrons ; les chevrons visibles sont l'affichage du champ. Le document est ouvert, modifié puis enregistré par Writer lui-même ; le modèle original n'est pas modifié.

Chaque nouveau dossier contient également `candidature.json`, une copie de sauvegarde des informations principales. Ce fichier est écrit après la mise à jour du CSV et n'est pas lu par l'application. Si sa création échoue, l'erreur l'indique explicitement ; la candidature et son entrée CSV restent enregistrées. Si la même URL figure déjà dans le CSV, le programme ne crée pas de dossier et affiche **« Candidature déjà trouvée »**.

Pour supprimer la candidature ajoutée le plus récemment, lancez `powershell -ExecutionPolicy Bypass -File .\windows\remove-latest-application.ps1` depuis le dossier du projet. Le script se base sur la date du CSV, affiche le dossier, le site, l'intitulé et l'URL avant de demander de taper exactement `SUPPRIMER`, puis retire le dossier et son entrée du registre. Pour tester ou utiliser un autre répertoire, vous pouvez fournir `-ApplicationsDirectory "C:\chemin\des\candidatures"`.

Après une mise à jour du compagnon, reconstruisez et relancez l'installateur, puis fermez et rouvrez Firefox pour qu'il relise son manifeste Native Messaging.