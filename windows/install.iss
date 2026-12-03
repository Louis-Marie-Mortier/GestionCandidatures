#include "compiler:ISPPBuiltins.iss"

#define BuildDirectory AddBackslash(SourcePath) + "build"
#define ModelsLibrary BuildDirectory + "\GestionCandidaturesModels.dll"
#define UserInfoExecutable BuildDirectory + "\GestionCandidaturesUserInfo.exe"
#define HostExecutable BuildDirectory + "\GestionCandidaturesHost.exe"
#define PrecompileScript AddBackslash(SourcePath) + "precompilation.ps1"

#if Exec("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File " + AddQuotes(PrecompileScript) + " -LibPath " + AddQuotes(ModelsLibrary) + " -UsrInfoFormPath " + AddQuotes(UserInfoExecutable) + " -JobInfoFormPath " + AddQuotes(HostExecutable), SourcePath, 1, SW_HIDE) != 0
  #error "La precompilation du compagnon C# a echoue. Consultez la sortie PowerShell."
#endif

#define CultureGenerator AddBackslash(SourcePath) + "generate-template-cultures.ps1"
#if Exec("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File " + AddQuotes(CultureGenerator) + " -TemplateDirectory " + AddQuotes(AddBackslash(SourcePath) + "Lettres_de_motivations-generiques") + " -OutputDirectory " + AddQuotes(BuildDirectory) + " -MonolingualCulture fr-FR", SourcePath, 1, SW_HIDE) != 0
  #error "La generation des cultures de lettres a echoue."
#endif

#define LanguageSearchMask AddBackslash(SourcePath) + "Lettres_de_motivations-generiques\*"

#define FilesSearchHandle
#define FilesSearchResult
#sub EmitLanguageFiles
  #define LanguageName FindGetFileName(FilesSearchHandle)
  #if (LanguageName != ".") && (LanguageName != "..") && DirExists(AddBackslash(SourcePath) + "Lettres_de_motivations-generiques\" + LanguageName)
    #emit 'Source: "Lettres_de_motivations-generiques\' + LanguageName + '\*.odt"; DestDir: "{app}\LettresGeneriques\' + LanguageName + '"; Flags: ignoreversion; Components: lang\' + StringChange(LanguageName, "-", "_") + ';'
  #endif
  #undef LanguageName
#endsub

[Setup]
AppId={{A4F32DC7-AFA9-4B5A-9D91-F46308724A12}
AppName=Gestion des candidatures
AppVersion=1.0.0
DefaultDirName={userappdata}\GestionCandidatures
DefaultGroupName=Gestion des candidatures
DisableProgramGroupPage=yes
OutputDir=.
OutputBaseFilename=GestionCandidaturesSetup
Compression=lzma2
SolidCompression=yes
PrivilegesRequired=lowest
WizardStyle=modern
Uninstallable=yes

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Types]
Name: "monolingue"; Description: "Un seul modèle de lettre générique"
Name: "multilingue"; Description: "Plusieurs modèles de lettres génériques"; Flags: iscustom

[Components]
Name: "lang"; Description: "nouvelles langues";
Name: "lang\fr_FR"; Description: "français (France)"; Types: multilingue; Languages: not french
Name: "lang\fr_FR"; Description: "français (France)"; Types: multilingue monolingue; Languages: french
Name: "lang\en_GB"; Description: "anglais (Grande-Bretagne)"; Types: multilingue;

[Tasks]
Name: "preinstanciation"; Description: "Pré-instancier les modèles génériques installés dans le dossier des lettres actives."; Components: lang
;Name: "preinstantiation_existants"; Description: "Pré-instancier les modèles de lettres génériques préexistants dans le dossier de candidatures."; Flags: unchecked

[Files]
Source: "{#ModelsLibrary}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#UserInfoExecutable}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#HostExecutable}"; DestDir: "{app}"; Flags: ignoreversion
Source: "replace-letter-placeholders.py"; DestDir: "{app}"; DestName: "replace-letter-placeholder.py"; Flags: ignoreversion
#for {FilesSearchHandle = FilesSearchResult = FindFirst(LanguageSearchMask, faDirectory); FilesSearchResult; FilesSearchResult = FindNext(FilesSearchHandle)} EmitLanguageFiles
#if FilesSearchHandle
  #call FindClose(FilesSearchHandle)
#endif
;Source: "Lettres_de_motivations-generiques\fr-FR\lettre_de_motivation-generique.odt"; DestDir: "{app}\LettresGeneriques\fr-FR"; Flags: ignoreversion; Components: lang\fr_FR
Source: "Lettres_de_motivations-generiques\README.txt"; DestDir: "{app}\LettresGeneriques"; Flags: ignoreversion
Source: "..\extension\f1e1c124ab9f48d49961-1.0.0.xpi"; DestDir: "{app}"; DestName: "GestionCandidatures.xpi"; Flags: ignoreversion

[Icons]
;Name: "{autoprograms}\Gestion des candidatures\Informations personnelles"; Filename: "{app}\GestionCandidaturesUserInfo.exe"

[Registry]
Root: HKCU; Subkey: "Software\Mozilla\NativeMessagingHosts\com.gestioncandidatures.native"; ValueType: string; ValueName: ""; ValueData: "{app}\native-host-manifest.json"; Flags: uninsdeletekey

[Run]
Filename: "{app}\GestionCandidaturesUserInfo.exe"; Description: "Pré-instancier les modèles génériques installés"; Flags: waituntilterminated skipifsilent; Tasks: preinstanciation
Filename: "{app}\GestionCandidatures.xpi"; Description: "Ouvrir le module complementaire dans Firefox"; Flags: postinstall shellexec skipifsilent

[UninstallDelete]
Type: files; Name: "{userappdata}\GestionCandidatures\config.json"
Type: dirifempty; Name: "{userappdata}\GestionCandidatures"
Type: files; Name: "{app}\native-host-manifest.json"
Type: dirifempty; Name: "{app}"

[Code]
var
  ApplicationsPage: TInputDirWizardPage;
  LettersPage: TInputDirWizardPage;
  LibreOfficeProgramDirectory: String;
const
  GenericLettersDirectoryName = 'LettresGeneriques';
  LettersDirectoryName = 'LettresGeneriques';

function FindLibreOfficeProgramDirectory(var ProgramDirectory: String): Boolean;
var
  Candidate: String;
  RemainingPath: String;
  PathSeparator: Integer;
begin
  Result := False;
  ProgramDirectory := '';
  RemainingPath :=
    GetEnv('ProgramFiles') + '\LibreOffice\program;' +
    GetEnv('ProgramW6432') + '\LibreOffice\program;' +
    GetEnv('ProgramFiles(x86)') + '\LibreOffice\program;' +
    GetEnv('PATH');

  while RemainingPath <> '' do
  begin
    PathSeparator := Pos(';', RemainingPath);
    if PathSeparator = 0 then
    begin
      Candidate := Trim(RemainingPath);
      RemainingPath := '';
    end
    else
    begin
      Candidate := Trim(Copy(RemainingPath, 1, PathSeparator - 1));
      Delete(RemainingPath, 1, PathSeparator);
    end;

    if (Length(Candidate) >= 2) and
       (Candidate[1] = '"') and
       (Candidate[Length(Candidate)] = '"') then
      Candidate := Copy(Candidate, 2, Length(Candidate) - 2);

    if (Candidate <> '') and 
      FileExists(AddBackslash(Candidate) + 'soffice.exe') and
      FileExists(AddBackslash(Candidate) + 'python.exe') then
    begin
      ProgramDirectory := Candidate;
      Result := True;
      Exit;
    end;
  end;
end;

function InitializeSetup(): Boolean;
begin
  Result := False;

  if not IsDotNetInstalled(net45, 0) then
  begin
    MsgBox(
      'Microsoft .NET Framework 4.5 ou une version ulterieure est requis.',
      mbError, MB_OK);
    Exit;
  end;

  if not FindLibreOfficeProgramDirectory(LibreOfficeProgramDirectory) then
  begin
    MsgBox(
      'LibreOffice avec son interpreteur Python UNO est introuvable.',
      mbError, MB_OK);
    Exit;
  end;

  Result := True;
end;

procedure InitializeWizard;
begin
  ApplicationsPage := CreateInputDirPage(
    wpSelectDir,
    'Dossier des candidatures',
    'Choisissez le dossier dans lequel enregistrer les candidatures.',
    'Ce dossier contiendra les sous-dossiers de candidatures et le registre candidatures.csv.',
    False, '');
  ApplicationsPage.Add('');
  ApplicationsPage.Values[0] :=
    GetPreviousData(
      'ApplicationsDirectory',
      ExpandConstant('{userdocs}\Candidatures'));

  LettersPage := CreateInputDirPage(
    ApplicationsPage.ID,
    'Dossier des lettres de motivation preinstanciees',
    'Choisissez le dossier qui contiendra vos lettres préinstanciees.',
    'Le modele generique fourni est selectionne par defaut ; vous pouvez choisir un autre fichier ODT.',
    True, LettersDirectoryName);
  LettersPage.Add('');
  LettersPage.Values[0] := GetPreviousData('LettersDirectory', '');
end;

function JsonEscape(const Value: String): String;
var
  I: Integer;
begin
  Result := '';
  for I := 1 to Length(Value) do
  begin
    case Ord(Value[I]) of
      34: Result := Result + '\"';
      92: Result := Result + '\\';
      8: Result := Result + '\b';
      9: Result := Result + '\t';
      10: Result := Result + '\n';
      12: Result := Result + '\f';
      13: Result := Result + '\r';
    else
      Result := Result + Value[I];
    end;
  end;
end;

procedure WriteUtf8File(const FileName, Contents: String);
begin
  if not SaveStringToFile(FileName, Utf8Encode(Contents), False) then
    RaiseException('Impossible d''ecrire le fichier : ' + FileName);
end;

procedure CreateConfiguration;
var
  InstallDirectory: String;
  ConfigDirectory: String;
  ApplicationsDirectory: String;
  LettersDirectory: String;
  HostExecutablePath: String;
  PlaceholderScriptPath: String;
  LibreOfficeExecutable: String;
  LibreOfficePython: String;
  ConfigJson: String;
  ManifestJson: String;
begin
  InstallDirectory := ExpandConstant('{app}');
  ConfigDirectory := ExpandConstant('{userappdata}\GestionCandidatures');
  ApplicationsDirectory := ApplicationsPage.Values[0];
  LettersDirectory := LettersPage.Values[0];
  HostExecutablePath := AddBackslash(InstallDirectory) + 'GestionCandidaturesHost.exe';
  PlaceholderScriptPath := AddBackslash(InstallDirectory) + 'replace-letter-placeholder.py';
  LibreOfficeExecutable := AddBackslash(LibreOfficeProgramDirectory) + 'soffice.exe';
  LibreOfficePython := AddBackslash(LibreOfficeProgramDirectory) + 'python.exe';

  if not ForceDirectories(ApplicationsDirectory) then
    RaiseException('Impossible de creer le dossier des candidatures : ' + ApplicationsDirectory);
  if not ForceDirectories(ConfigDirectory) then
    RaiseException('Impossible de creer le dossier de configuration : ' + ConfigDirectory);

  ConfigJson :=
    '{' + #13#10 +
    '  "applicationsDirectory": "' + JsonEscape(ApplicationsDirectory) + '",' + #13#10 +
    '  "letterTemplatesDirectory": "' + JsonEscape(LettersDirectory) + '",' + #13#10 +
    '  "libreOfficeExecutable": "' + JsonEscape(LibreOfficeExecutable) + '",' + #13#10 +
    '  "libreOfficePython": "' + JsonEscape(LibreOfficePython) + '",' + #13#10 +
    '  "placeholderScript": "' + JsonEscape(PlaceholderScriptPath) + '"' + #13#10 +
    '}';
  ManifestJson :=
    '{' + #13#10 +
    '  "name": "com.gestioncandidatures.native",' + #13#10 +
    '  "description": "Enregistre une candidature et copie le modele de lettre.",' + #13#10 +
    '  "path": "' + JsonEscape(HostExecutablePath) + '",' + #13#10 +
    '  "type": "stdio",' + #13#10 +
    '  "allowed_extensions": ["gestioncandidatures@example.com"]' + #13#10 +
    '}';

  WriteUtf8File(AddBackslash(ConfigDirectory) + 'config.json', ConfigJson);
  WriteUtf8File(AddBackslash(InstallDirectory) + 'native-host-manifest.json', ManifestJson);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    CreateConfiguration;
end;

function IsAbsoluteWindowsPath(const Path: String): Boolean;
begin
  Result := False;
  if Length(Path) >= 3 then
    if (Path[2] = ':') and (Path[3] = '\') then
      Result := True;
  if Length(Path) >= 2 then
    if (Path[1] = '\') and (Path[2] = '\') then
      Result := True;
end;

function IsPathWithin(const BaseDirectory, CandidateDirectory: String): Boolean;
var
  NormalizedBase: String;
  NormalizedCandidate: String;
begin
  NormalizedBase := AddBackslash(ExpandFileName(BaseDirectory));
  NormalizedCandidate := AddBackslash(ExpandFileName(CandidateDirectory));
  Result :=
    (CompareText(NormalizedCandidate, NormalizedBase) = 0) or
    (Pos(NormalizedBase, NormalizedCandidate) = 1);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  LettersDirectory: String; 
  BundledLetterPath: String;
begin
  Result := True;

  if CurPageID = ApplicationsPage.ID then
  begin
    if not IsAbsoluteWindowsPath(Trim(ApplicationsPage.Values[0])) then
    begin
      MsgBox(
        'Choisissez un chemin absolu pour le dossier des candidatures.',
        mbError, MB_OK);
      Result := False;
      Exit;
    end;
  end;
  if CurPageID = LettersPage.ID then
  begin
    LettersDirectory := Trim(LettersPage.Values[0]);
    if not IsAbsoluteWindowsPath(LettersDirectory) then
    begin
      MsgBox(
        'Choisissez un chemin absolu pour le dossier des lettres.',
        mbError, MB_OK);
      Result := False;
      Exit;
    end;

    if IsPathWithin(
         AddBackslash(ExpandConstant('{app}')) + GenericLettersDirectoryName,
         LettersDirectory) or
       IsPathWithin(
         LettersDirectory,
         AddBackslash(ExpandConstant('{app}')) + GenericLettersDirectoryName) then
    begin
      MsgBox(
        'Le dossier des lettres ne peut pas etre le dossier des modeles generiques ni se trouver dedans.',
        mbError, MB_OK);
      Result := False;
      Exit;
    end;
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = LettersPage.ID) and (LettersPage.Values[0] = '') then
    LettersPage.Values[0] := AddBackslash(ApplicationsPage.Values[0]) + LettersDirectoryName;
end;

procedure RegisterPreviousData(PreviousDataKey: Integer);
begin
  SetPreviousData(
    PreviousDataKey,
    'ApplicationsDirectory',
    ApplicationsPage.Values[0]);
  SetPreviousData(
    PreviousDataKey,
    'LettersDirectory',
    LettersPage.Values[0]);
end;
