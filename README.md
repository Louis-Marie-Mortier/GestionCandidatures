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

Les contributions sont les bienvenues, et je vous prie de me les soumettre! Voici quelques guides pour manipuler le projet, le modifier et le tester ensuite.

### Prérequis supplémentaires

En plus de Firefox, Windows et LibreOffice, vous aurez besoin de :

- Visual Studio 2022 Community avec le workload **.NET desktop development** et le targeting pack **.NET Framework 4.8**.
- Inno Setup 6.2.0 ou une version plus récente.
- Pour compiler depuis Visual Studio Code, l'installation de l'extension [Inno Setup](https://marketplace.visualstudio.com/items?itemName=Chouzz.vscode-innosetup) chouzz.vscode-innosetup correspondante est recommandée.

La compilation n'a pas besoin de SDK .NET, de Node.js ni de droits administrateur.

### Structure du projet

- `extension\` contient l'extension Firefox : manifeste, menu contextuel et échange avec le compagnon.
- `windows\host.cs` contient le compagnon Native Messaging chargé d'enregistrer les candidatures.
- `windows\host-models.cs` contient les modèles et les règles communes.
- `windows\user-info-fill.cs` contient le formulaire d'informations personnelles.
- `windows\replace-letter-placeholders.py` personnalise les modèles ODT avec LibreOffice UNO.
- `windows\precompilation.ps1` compile les sources C# dans `windows\build`.
- `windows\install.iss` construit l'installateur Inno Setup.
- `windows\Lettres_de_motivations-generiques\` contient les modèles génériques, classés par culture.

Le fichier `candidatures.csv` est la source de vérité. Toute modification des données enregistrées doit préserver son encodage UTF-8 avec BOM, son séparateur `;` et ses colonnes actuelles :
`dossier`, `date_telechargement`, `url`, `site_emploi`, `entreprise`, `intitule_poste`.

### Compiler et installer

Pour compiler, l'extension **chouzz.vscode-innosetup** vous permettra de le faire par simple clic (à condition d'y avoir bien configuré le paramètre **innosetup.pathToIscc**sur le chemin du compilateur d'inno setup), mais vous pouvez aussi utiliser la ligne de commande ou Inno Setup.

En ligne de commande, exécutez :

```powershell
mon\chemin\vers\ISCC.exe .\windows\install.iss
```

Dans l'IDE Inno Setup, ouvrez `windows\install.iss` et cliquez sur **Compiler**.

Pendant la compilation, `install.iss` lance automatiquement `precompilation.ps1`, qui produit les exécutables dans `windows\build`. L'installateur est créé à la racine du projet sous le nom `GestionCandidaturesSetup.exe`.

L'installateur vérifie la présence de LibreOffice avec Python UNO. Il demande ensuite le dossier des candidatures, le dossier des lettres actives et les langues à installer. Il peut aussi pré-instancier les modèles génériques.

### Tester l'extension

Pendant le développement, ouvrez `about:debugging#/runtime/this-firefox`, choisissez **Charger un module complémentaire temporaire…**, puis sélectionnez `extension\manifest.json`.

Ce chargement est temporaire : il est perdu au redémarrage de Firefox. Conservez l'identifiant `gestioncandidatures@example.com`, partagé entre le manifeste, l'extension signée et le registre Native Messaging.

Pour une installation durable, le XPI doit être signé par Mozilla ou construit et signé via Mozilla Add-ons. Le fichier signé déjà préparé se trouve dans `extension\`.

Après chaque modification du compagnon ou de son manifeste Native Messaging :

1. reconstruisez et relancez l'installateur ;
2. fermez complètement Firefox ;
3. rouvrez Firefox pour qu'il recharge le compagnon.

### Tester une candidature

Faites un clic droit sur une page d'offre, puis choisissez **Ajouter à mes candidatures**. Vérifiez au minimum :

- le préremplissage de l'entreprise, du titre, du site et du nom du dossier ;
- la détection d'une URL déjà enregistrée ;
- la création du dossier et du fichier `candidature.json` ;
- la mise à jour de `candidatures.csv` ;
- la personnalisation du document ODT ;
- les messages affichés en cas de modèle absent ou de champ manquant.

Pour supprimer rapidement la candidature la plus récente avec confirmation, lancez depuis la racine du projet :

```powershell
powershell -ExecutionPolicy Bypass -File .\windows\remove-latest-application.ps1
```

Le script utilise par défaut le dossier configuré dans `%APPDATA%\GestionCandidatures\config.json`. Pour tester avec un autre dossier :

```powershell
powershell -ExecutionPolicy Bypass -File .\windows\remove-latest-application.ps1 -ApplicationsDirectory "C:\chemin\des\candidatures"
```

### Modifier les lettres ODT

Dans LibreOffice Writer, insérez de vrais champs placeholder avec **Insertion > Champ > Plus de champs > Fonctions > Espace réservé**. Utilisez exactement les textes suivants, sans chevrons :

- `Nom de l'entreprise`
- `Lieu de l'entreprise`
- `Intitulé de l'offre`

Placez les modèles génériques dans `windows\Lettres_de_motivations-generiques\<culture>\`. Les originaux ne sont jamais modifiés : une copie personnalisée est enregistrée dans le dossier des lettres actives.