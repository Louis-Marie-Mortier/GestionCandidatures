#include "compiler:ISPPBuiltins.iss"

#define BuildDirectory AddBackslash(SourcePath) + "build"
#define HostExecutable BuildDirectory + "\GestionCandidaturesHost.exe"
#define PrecompileScript AddBackslash(SourcePath) + "precompilation.ps1"

#if Exec("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File " + AddQuotes(PrecompileScript) + " -OutputPath " + AddQuotes(HostExecutable), SourcePath, 1, SW_HIDE) != 0
  #error "La precompilation du compagnon C# a echoue. Consultez la sortie PowerShell."
#endif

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

[Files]
Source: "{#HostExecutable}"; DestDir: "{app}"; Flags: ignoreversion
Source: "replace-letter-placeholders.py"; DestDir: "{app}"; DestName: "replace-letter-placeholder.py"; Flags: ignoreversion
Source: "..\lettre_de_motivation-generique.odt"; DestDir: "{app}"; DestName: "lettre_de_motivation_generique.odt"; Flags: ignoreversion
Source: "..\extension\f1e1c124ab9f48d49961-1.0.0.xpi"; DestDir: "{app}"; DestName: "GestionCandidatures.xpi"; Flags: ignoreversion

[Registry]
Root: HKCU; Subkey: "Software\Mozilla\NativeMessagingHosts\com.gestioncandidatures.native"; ValueType: string; ValueName: ""; ValueData: "{app}\native-host-manifest.json"; Flags: uninsdeletekey

[Run]
Filename: "{app}\GestionCandidatures.xpi"; Description: "Ouvrir le module complementaire dans Firefox"; Flags: postinstall shellexec skipifsilent

[UninstallDelete]
Type: files; Name: "{app}\config.json"
Type: files; Name: "{app}\native-host-manifest.json"
Type: dirifempty; Name: "{app}"

[Code]
var
  ApplicationsPage: TInputDirWizardPage;
  LetterPage: TInputFileWizardPage;
  LibreOfficeProgramDirectory: String;

const
  BundledLetterName = 'lettre_de_motivation_generique.odt';

function IsLibreOfficeProgramDirectory(const Directory: String): Boolean;
begin
  Result :=
    FileExists(AddBackslash(Directory) + 'soffice.exe') and
    FileExists(AddBackslash(Directory) + 'python.exe');
end;

function FindLibreOfficeProgramDirectory(var ProgramDirectory: String): Boolean;
var
  Candidate: String;
  RemainingPath: String;
  PathSeparator: Integer;
begin
  Result := False;
  ProgramDirectory := '';

  Candidate := GetEnv('ProgramFiles');
  if (Candidate <> '') and
     IsLibreOfficeProgramDirectory(AddBackslash(Candidate) + 'LibreOffice\program') then
  begin
    ProgramDirectory := AddBackslash(Candidate) + 'LibreOffice\program';
    Result := True;
    Exit;
  end;

  Candidate := GetEnv('ProgramW6432');
  if (Candidate <> '') and
     IsLibreOfficeProgramDirectory(AddBackslash(Candidate) + 'LibreOffice\program') then
  begin
    ProgramDirectory := AddBackslash(Candidate) + 'LibreOffice\program';
    Result := True;
    Exit;
  end;

  Candidate := GetEnv('ProgramFiles(x86)');
  if (Candidate <> '') and
     IsLibreOfficeProgramDirectory(AddBackslash(Candidate) + 'LibreOffice\program') then
  begin
    ProgramDirectory := AddBackslash(Candidate) + 'LibreOffice\program';
    Result := True;
    Exit;
  end;

  RemainingPath := GetEnv('PATH');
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

    if (Candidate <> '') and IsLibreOfficeProgramDirectory(Candidate) then
    begin
      ProgramDirectory := Candidate;
      Result := True;
      Exit;
    end;
  end;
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
    RaiseException('Impossible d''ecrire le fichier de configuration : ' + FileName);
end;

procedure InitializeWizard;
begin
  ApplicationsPage := CreateInputDirPage(
    wpSelectDir,
    'Dossier des candidatures',
    'Choisissez le dossier dans lequel enregistrer les candidatures.',
    'Ce dossier contiendra les sous-dossiers de candidatures et le registre candidatures.csv.',
    False,
    '');
  ApplicationsPage.Add('');
  ApplicationsPage.Values[0] :=
    ExpandConstant('{userdocs}\administratifs\2599_premier-emploi');

  LetterPage := CreateInputFilePage(
    ApplicationsPage.ID,
    'Modele de lettre de motivation',
    'Choisissez le fichier ODT a utiliser pour les nouvelles candidatures.',
    'Le modele generique fourni est selectionne par defaut ; vous pouvez choisir un autre fichier ODT.');
  LetterPage.Add(
    'Fichier du modele :',
    'Documents OpenDocument Text (*.odt)|*.odt',
    '.odt');
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = LetterPage.ID) and (LetterPage.Values[0] = '') then
    LetterPage.Values[0] :=
      AddBackslash(ExpandConstant('{app}')) + BundledLetterName;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  BundledLetterPath: String;
begin
  Result := True;

  if CurPageID = ApplicationsPage.ID then
  begin
    if not IsAbsoluteWindowsPath(Trim(ApplicationsPage.Values[0])) then
    begin
      MsgBox(
        'Choisissez un chemin absolu pour le dossier des candidatures.',
        mbError,
        MB_OK);
      Result := False;
      Exit;
    end;
  end;

  if CurPageID = LetterPage.ID then
  begin
    BundledLetterPath := AddBackslash(ExpandConstant('{app}')) + BundledLetterName;
    if not IsAbsoluteWindowsPath(Trim(LetterPage.Values[0])) or
       (CompareText(ExtractFileExt(LetterPage.Values[0]), '.odt') <> 0) or
       ((CompareText(LetterPage.Values[0], BundledLetterPath) <> 0) and
        not FileExists(LetterPage.Values[0])) then
    begin
      MsgBox(
        'Le modele indique est introuvable. Choisissez un fichier existant ou conservez le modele generique fourni.',
        mbError,
        MB_OK);
      Result := False;
      Exit;
    end;

    if not FindLibreOfficeProgramDirectory(LibreOfficeProgramDirectory) then
    begin
      MsgBox(
        'LibreOffice avec son interpreteur Python UNO est requis. Installez LibreOffice puis relancez cet installateur.',
        mbError,
        MB_OK);
      Result := False;
      Exit;
    end;
  end;
end;

procedure CreateConfiguration;
var
  InstallDirectory: String;
  ApplicationsDirectory: String;
  LetterTemplate: String;
  HostExecutablePath: String;
  PlaceholderScriptPath: String;
  LibreOfficeExecutable: String;
  LibreOfficePython: String;
  ConfigJson: String;
  ManifestJson: String;
begin
  InstallDirectory := ExpandConstant('{app}');
  ApplicationsDirectory := ApplicationsPage.Values[0];
  LetterTemplate := LetterPage.Values[0];
  HostExecutablePath := AddBackslash(InstallDirectory) + 'GestionCandidaturesHost.exe';
  PlaceholderScriptPath := AddBackslash(InstallDirectory) + 'replace-letter-placeholder.py';
  LibreOfficeExecutable := AddBackslash(LibreOfficeProgramDirectory) + 'soffice.exe';
  LibreOfficePython := AddBackslash(LibreOfficeProgramDirectory) + 'python.exe';

  if (Trim(ApplicationsDirectory) = '') then
    RaiseException('Le dossier des candidatures est obligatoire.');
  if not DirExists(ApplicationsDirectory) and not ForceDirectories(ApplicationsDirectory) then
    RaiseException('Impossible de creer le dossier des candidatures : ' + ApplicationsDirectory);

  ConfigJson :=
    '{' + #13#10 +
    '  "applicationsDirectory": "' + JsonEscape(ApplicationsDirectory) + '",' + #13#10 +
    '  "letterTemplate": "' + JsonEscape(LetterTemplate) + '",' + #13#10 +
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

  WriteUtf8File(AddBackslash(InstallDirectory) + 'config.json', ConfigJson);
  WriteUtf8File(AddBackslash(InstallDirectory) + 'native-host-manifest.json', ManifestJson);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if LibreOfficeProgramDirectory = '' then
      if not FindLibreOfficeProgramDirectory(LibreOfficeProgramDirectory) then
        RaiseException('LibreOffice avec son interpreteur Python UNO est introuvable.');
    CreateConfiguration;
  end;
end;