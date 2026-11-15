#include "compiler:ISPPBuiltins.iss"

#define BuildDirectory AddBackslash(SourcePath) + "build"
#define HostExecutable BuildDirectory + "\GestionCandidaturesHost.exe"
#define PrecompileScript AddBackslash(SourcePath) + "precompilation.ps1"

#if Exec("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File " + AddQuotes(PrecompileScript) + " -OutputPath " + AddQuotes(HostExecutable), SourcePath, 1, SW_HIDE) != 0
  #error "La precompilation du compagnon C# a echoue. Consultez la sortie PowerShell."
#endif

#define ComponentSearchHandle
#define ComponentSearchResult
#define LanguageSearchMask AddBackslash(SourcePath) + "Lettres_de_motivations-generiques\*"
#sub EmitLanguageComponent
  #define LanguageName FindGetFileName(ComponentSearchHandle)
  #if (LanguageName != ".") && (LanguageName != "..") && DirExists(AddBackslash(SourcePath) + "Lettres_de_motivations-generiques\" + LanguageName)
    #define ComponentName StringChange(LanguageName, "-", "_")
    #emit 'Name: "lang_' + ComponentName + '"; Description: "' + LanguageName + '"; Types: full'
    #undef ComponentName
  #endif
  #undef LanguageName
#endsub
#define RegistrationSearchHandle
#define RegistrationSearchResult
#sub EmitLanguageRegistration
  #define LanguageName FindGetFileName(RegistrationSearchHandle)
  #if (LanguageName != ".") && (LanguageName != "..") && DirExists(AddBackslash(SourcePath) + "Lettres_de_motivations-generiques\" + LanguageName)
    #emit '  RegisterTemplateLanguage(''' + LanguageName + ''');'
  #endif
  #undef LanguageName
#endsub
#define FilesSearchHandle
#define FilesSearchResult
#sub EmitLanguageFiles
  #define LanguageName FindGetFileName(FilesSearchHandle)
  #if (LanguageName != ".") && (LanguageName != "..") && DirExists(AddBackslash(SourcePath) + "Lettres_de_motivations-generiques\" + LanguageName)
    #define ComponentName StringChange(LanguageName, "-", "_")
    #emit 'Source: "Lettres_de_motivations-generiques\' + LanguageName + '\*.odt"; DestDir: "{app}\LettresGeneriques\' + LanguageName + '"; Components: lang_' + ComponentName + '; Flags: ignoreversion'
    #undef ComponentName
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
Name: "full"; Description: "Toutes les langues disponibles"

[Components]
#for {ComponentSearchHandle = ComponentSearchResult = FindFirst(LanguageSearchMask, faDirectory); ComponentSearchResult; ComponentSearchResult = FindNext(ComponentSearchHandle)} EmitLanguageComponent
#if ComponentSearchHandle
  #call FindClose(ComponentSearchHandle)
#endif

[Files]
Source: "{#HostExecutable}"; DestDir: "{app}"; Flags: ignoreversion
Source: "replace-letter-placeholders.py"; DestDir: "{app}"; DestName: "replace-letter-placeholder.py"; Flags: ignoreversion
#for {FilesSearchHandle = FilesSearchResult = FindFirst(LanguageSearchMask, faDirectory); FilesSearchResult; FilesSearchResult = FindNext(FilesSearchHandle)} EmitLanguageFiles
#if FilesSearchHandle
  #call FindClose(FilesSearchHandle)
#endif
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
  LettersDirectoryPage: TInputDirWizardPage;
  ActionsPage: TWizardPage;
  PersonalInfoPage: TWizardPage;
  ActionList: TNewCheckListBox;
  FirstNameEdit: TNewEdit;
  LastNameEdit: TNewEdit;
  TemplateLanguages: TStringList;
  KeepActionIndexes: array of Integer;
  ReplaceActionIndexes: array of Integer;
  AddActionIndexes: array of Integer;
  CreateActionIndexes: array of Integer;
  LibreOfficeProgramDirectory: String;
  TotalMissingPlaceholderCount: Integer;

const
  ActionNone = 0;
  ActionKeep = 1;
  ActionReplace = 2;
  ActionAdd = 3;
  ActionCreate = 4;
  GenericLettersDirectory = 'LettresGeneriques';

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

procedure RegisterTemplateLanguage(const LanguageName: String);
begin
  if TemplateLanguages.IndexOf(LanguageName) < 0 then
    TemplateLanguages.Add(LanguageName);
end;

function LanguageComponentName(const LanguageName: String): String;
var
  ComponentName: String;
begin
  ComponentName := LanguageName;
  StringChange(ComponentName, '-', '_');
  Result := 'lang_' + ComponentName;
end;

function CountOdtFiles(const Directory: String): Integer;
var
  FindRec: TFindRec;
begin
  Result := 0;
  if not DirExists(Directory) then
    Exit;

  if FindFirst(AddBackslash(Directory) + '*.odt', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) = 0 then
          Result := Result + 1;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

function SelectedLanguageCount: Integer;
var
  I: Integer;
begin
  Result := 0;
  for I := 0 to TemplateLanguages.Count - 1 do
    if WizardIsComponentSelected(LanguageComponentName(TemplateLanguages[I])) then
      Result := Result + 1;
end;

procedure PopulateActionsPage;
var
  I: Integer;
  ExistingCount: Integer;
  LanguageDirectory: String;
begin
  ActionList.Items.Clear;
  SetArrayLength(KeepActionIndexes, TemplateLanguages.Count);
  SetArrayLength(ReplaceActionIndexes, TemplateLanguages.Count);
  SetArrayLength(AddActionIndexes, TemplateLanguages.Count);
  SetArrayLength(CreateActionIndexes, TemplateLanguages.Count);
  for I := 0 to TemplateLanguages.Count - 1 do
  begin
    KeepActionIndexes[I] := -1;
    ReplaceActionIndexes[I] := -1;
    AddActionIndexes[I] := -1;
    CreateActionIndexes[I] := -1;
    if WizardIsComponentSelected(LanguageComponentName(TemplateLanguages[I])) then
    begin
      LanguageDirectory :=
        AddBackslash(LettersDirectoryPage.Values[0]) + TemplateLanguages[I];
      ExistingCount := CountOdtFiles(LanguageDirectory);
      if ExistingCount > 0 then
      begin
        ActionList.AddGroup(
          TemplateLanguages[I] + ' (' + IntToStr(ExistingCount) + ' fichier(s) existant(s))',
          '',
          0,
          nil);
        KeepActionIndexes[I] := ActionList.AddRadioButton(
          'Conserver les lettres existantes',
          '',
          1,
          True,
          True,
          nil);
        ReplaceActionIndexes[I] := ActionList.AddRadioButton(
          'Remplacer les lettres existantes (avec sauvegarde)',
          '',
          1,
          False,
          True,
          nil);
        AddActionIndexes[I] := ActionList.AddRadioButton(
          'Ajouter de nouvelles lettres',
          '',
          1,
          False,
          True,
          nil);
      end
      else
      begin
        ActionList.AddGroup(TemplateLanguages[I] + ' (aucune lettre existante)', '', 0, nil);
        CreateActionIndexes[I] := ActionList.AddRadioButton(
          'Creer les lettres personnalisees',
          '',
          1,
          True,
          True,
          nil);
      end;
    end;
  end;
end;

function SelectedAction(const LanguageIndex: Integer): Integer;
begin
  Result := ActionNone;
  if (LanguageIndex < 0) or (LanguageIndex >= GetArrayLength(KeepActionIndexes)) then
    Exit;
  if KeepActionIndexes[LanguageIndex] >= 0 then
    if ActionList.Checked[KeepActionIndexes[LanguageIndex]] then
    begin
      Result := ActionKeep;
      Exit;
    end;
  if ReplaceActionIndexes[LanguageIndex] >= 0 then
    if ActionList.Checked[ReplaceActionIndexes[LanguageIndex]] then
    begin
      Result := ActionReplace;
      Exit;
    end;
  if AddActionIndexes[LanguageIndex] >= 0 then
    if ActionList.Checked[AddActionIndexes[LanguageIndex]] then
    begin
      Result := ActionAdd;
      Exit;
    end;
  if CreateActionIndexes[LanguageIndex] >= 0 then
    if ActionList.Checked[CreateActionIndexes[LanguageIndex]] then
      Result := ActionCreate;
end;

function HasNewLettersAction: Boolean;
var
  I: Integer;
  Action: Integer;
begin
  Result := False;
  for I := 0 to TemplateLanguages.Count - 1 do
  begin
    Action := SelectedAction(I);
    if (Action = ActionReplace) or (Action = ActionAdd) or (Action = ActionCreate) then
    begin
      Result := True;
      Exit;
    end;
  end;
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

function SanitizeFileNamePart(const Value: String): String;
var
  I: Integer;
  Character: Char;
begin
  Result := '';
  for I := 1 to Length(Value) do
  begin
    Character := Value[I];
    if (Ord(Character) < 32) or
       (Character = '<') or (Character = '>') or (Character = ':') or
       (Character = '"') or (Character = '/') or (Character = '\') or
       (Character = '|') or (Character = '?') or (Character = '*') then
      Result := Result + '_'
    else
      Result := Result + Character;
  end;
  Result := Trim(Result);
  while Length(Result) > 0 do
  begin
    if (Result[Length(Result)] = '.') or (Result[Length(Result)] = ' ') then
      Delete(Result, Length(Result), 1)
    else
      Break;
  end;
  if Result = '' then
    Result := 'Inconnu';
end;

function QuoteCommandLineArgument(const Value: String): String;
var
  I: Integer;
  J: Integer;
  BackslashCount: Integer;
begin
  Result := '"';
  BackslashCount := 0;
  for I := 1 to Length(Value) do
  begin
    if Value[I] = '\' then
      BackslashCount := BackslashCount + 1
    else
    begin
      if Value[I] = '"' then
      begin
        for J := 1 to (BackslashCount * 2) + 1 do
          Result := Result + '\';
        Result := Result + '"';
      end
      else
      begin
        for J := 1 to BackslashCount do
          Result := Result + '\';
        Result := Result + Value[I];
      end;
      BackslashCount := 0;
    end;
  end;
  for J := 1 to BackslashCount * 2 do
    Result := Result + '\';
  Result := Result + '"';
end;

function UniqueLetterPath(const Directory, FileName: String): String;
var
  BaseName: String;
  Extension: String;
  Candidate: String;
  Suffix: Integer;
begin
  BaseName := ChangeFileExt(FileName, '');
  Extension := ExtractFileExt(FileName);
  Candidate := AddBackslash(Directory) + FileName;
  Suffix := 2;
  while FileExists(Candidate) or DirExists(Candidate) do
  begin
    Candidate :=
      AddBackslash(Directory) + BaseName + ' (' + IntToStr(Suffix) + ')' + Extension;
    Suffix := Suffix + 1;
  end;
  Result := Candidate;
end;

function CreateBackupDirectory(const LanguageDirectory: String): String;
var
  BaseName: String;
  Suffix: Integer;
begin
  BaseName := AddBackslash(LanguageDirectory) +
    'Archive-' + GetDateTimeString('yyyy-mm-dd_hh-nn-ss', #0, #0);
  Result := BaseName;
  Suffix := 2;
  while DirExists(Result) do
  begin
    Result := BaseName + '-' + IntToStr(Suffix);
    Suffix := Suffix + 1;
  end;
  if not ForceDirectories(Result) then
    RaiseException('Impossible de creer le dossier de sauvegarde : ' + Result);
end;

procedure ArchiveExistingLetters(const LanguageDirectory: String);
var
  FindRec: TFindRec;
  BackupDirectory: String;
  SourcePath: String;
  DestinationPath: String;
begin
  if CountOdtFiles(LanguageDirectory) = 0 then
    Exit;

  BackupDirectory := CreateBackupDirectory(LanguageDirectory);
  if FindFirst(AddBackslash(LanguageDirectory) + '*.odt', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) = 0 then
        begin
          SourcePath := AddBackslash(LanguageDirectory) + FindRec.Name;
          DestinationPath := AddBackslash(BackupDirectory) + FindRec.Name;
          if not RenameFile(SourcePath, DestinationPath) then
            RaiseException('Impossible de sauvegarder la lettre existante : ' + SourcePath);
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

procedure PersonalizeTemplate(
  const SourcePath, DestinationPath: String;
  const TemplateNumber: Integer);
var
  Parameters: String;
  ResultFile: String;
  ResultText: AnsiString;
  ResultCode: Integer;
  MissingCount: Integer;
begin
  if not CopyFile(SourcePath, DestinationPath, True) then
    RaiseException('Impossible de copier le modele : ' + SourcePath);

  ResultFile :=
    AddBackslash(ExpandConstant('{tmp}')) +
    'placeholder-count-' + IntToStr(TemplateNumber) + '.txt';
  if FileExists(ResultFile) and not DeleteFile(ResultFile) then
    RaiseException('Impossible de preparer le rapport de placeholders : ' + ResultFile);

  Parameters :=
    QuoteCommandLineArgument(AddBackslash(ExpandConstant('{app}')) + 'replace-letter-placeholder.py') +
    ' --executable=' + QuoteCommandLineArgument(AddBackslash(LibreOfficeProgramDirectory) + 'soffice.exe') +
    ' --document=' + QuoteCommandLineArgument(DestinationPath) +
    ' --last-name=' + QuoteCommandLineArgument(Trim(LastNameEdit.Text)) +
    ' --first-name=' + QuoteCommandLineArgument(Trim(FirstNameEdit.Text)) +
    ' --result-file=' + QuoteCommandLineArgument(ResultFile);
  if not Exec(
    AddBackslash(LibreOfficeProgramDirectory) + 'python.exe',
    Parameters,
    '',
    SW_HIDE,
    ewWaitUntilTerminated,
    ResultCode) then
    RaiseException(
      'Impossible de lancer la personnalisation de la lettre : ' + DestinationPath +
      '. ' + SysErrorMessage(ResultCode));
  if ResultCode <> 0 then
    RaiseException(
      'La personnalisation de la lettre a echoue (code ' + IntToStr(ResultCode) +
      ') : ' + DestinationPath);
  if not FileExists(ResultFile) or not LoadStringFromFile(ResultFile, ResultText) then
    RaiseException('Le script de personnalisation n''a pas fourni son rapport.');
  if not DeleteFile(ResultFile) then
    RaiseException('Impossible de supprimer le rapport temporaire : ' + ResultFile);
  MissingCount := StrToInt(Trim(ResultText));
  TotalMissingPlaceholderCount := TotalMissingPlaceholderCount + MissingCount;
end;

function CheckLetterPlaceholders(
  const DocumentPath: String;
  const CheckNumber: Integer): Integer;
var
  Parameters: String;
  ResultFile: String;
  ResultText: AnsiString;
  ResultCode: Integer;
begin
  Result := -1;
  ResultFile :=
    AddBackslash(ExpandConstant('{tmp}')) +
    'existing-placeholder-count-' + IntToStr(CheckNumber) + '.txt';
  if FileExists(ResultFile) and not DeleteFile(ResultFile) then
  begin
    MsgBox('Impossible de preparer la verification du modele : ' + DocumentPath, mbError, MB_OK);
    Exit;
  end;

  Parameters :=
    QuoteCommandLineArgument(AddBackslash(ExpandConstant('{app}')) + 'replace-letter-placeholder.py') +
    ' --executable=' + QuoteCommandLineArgument(AddBackslash(LibreOfficeProgramDirectory) + 'soffice.exe') +
    ' --document=' + QuoteCommandLineArgument(DocumentPath) +
    ' --company="" --location="" --title="" --check-only' +
    ' --result-file=' + QuoteCommandLineArgument(ResultFile);
  if not Exec(
    AddBackslash(LibreOfficeProgramDirectory) + 'python.exe',
    Parameters,
    '',
    SW_HIDE,
    ewWaitUntilTerminated,
    ResultCode) then
  begin
    MsgBox(
      'Impossible de verifier les champs du modele : ' + DocumentPath +
      '. ' + SysErrorMessage(ResultCode),
      mbError,
      MB_OK);
    Exit;
  end;
  if ResultCode <> 0 then
  begin
    MsgBox('La verification des champs a echoue pour le modele : ' + DocumentPath, mbError, MB_OK);
    Exit;
  end;
  if not FileExists(ResultFile) or not LoadStringFromFile(ResultFile, ResultText) then
  begin
    MsgBox('Le script de verification n''a pas fourni son rapport.', mbError, MB_OK);
    Exit;
  end;
  if not DeleteFile(ResultFile) then
  begin
    MsgBox('Impossible de supprimer le rapport temporaire : ' + ResultFile, mbError, MB_OK);
    Exit;
  end;

  Result := StrToInt(Trim(ResultText));
end;

function ConfirmKeepingExistingLetters: Boolean;
var
  I: Integer;
  MissingCount: Integer;
  MissingTotal: Integer;
  CheckedCount: Integer;
  CheckNumber: Integer;
  LanguageDirectory: String;
  FindRec: TFindRec;
  DocumentPath: String;
begin
  Result := True;
  MissingTotal := 0;
  CheckedCount := 0;
  CheckNumber := 0;
  for I := 0 to TemplateLanguages.Count - 1 do
  begin
    if SelectedAction(I) = ActionKeep then
    begin
      LanguageDirectory :=
        AddBackslash(LettersDirectoryPage.Values[0]) + TemplateLanguages[I];
      if FindFirst(AddBackslash(LanguageDirectory) + '*.odt', FindRec) then
      begin
        try
          repeat
            if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) = 0 then
            begin
              DocumentPath := AddBackslash(LanguageDirectory) + FindRec.Name;
              CheckNumber := CheckNumber + 1;
              MissingCount := CheckLetterPlaceholders(DocumentPath, CheckNumber);
              if MissingCount < 0 then
              begin
                Result := False;
                Exit;
              end;
              MissingTotal := MissingTotal + MissingCount;
              CheckedCount := CheckedCount + 1;
            end;
          until not FindNext(FindRec);
        finally
          FindClose(FindRec);
        end;
      end;
    end;
  end;

  if CheckedCount = 0 then
  begin
    MsgBox(
      'Aucune lettre existante n''a ete trouvee. Revenez en arriere pour choisir une autre action.',
      mbError,
      MB_OK);
    Result := False;
    Exit;
  end;

  if MissingTotal > 0 then
    Result := MsgBox(
      IntToStr(MissingTotal) +
        ' champ(s) attendu(s) manque(nt) dans les lettres conservees. Les conserver quand meme ?',
      mbConfirmation,
      MB_YESNO) = IDYES;
end;

procedure CreateActiveLetters;
var
  I: Integer;
  Action: Integer;
  LanguageName: String;
  SourceDirectory: String;
  DestinationDirectory: String;
  SourcePath: String;
  DestinationPath: String;
  FileName: String;
  BaseFileName: String;
  FindRec: TFindRec;
  TemplateNumber: Integer;
begin
  TemplateNumber := 0;
  TotalMissingPlaceholderCount := 0;
  for I := 0 to TemplateLanguages.Count - 1 do
  begin
    Action := SelectedAction(I);
    if (Action = ActionReplace) or (Action = ActionAdd) or (Action = ActionCreate) then
    begin
      LanguageName := TemplateLanguages[I];
      SourceDirectory :=
        AddBackslash(ExpandConstant('{app}')) + GenericLettersDirectory + '\' + LanguageName;
      DestinationDirectory :=
        AddBackslash(LettersDirectoryPage.Values[0]) + LanguageName;
      if not ForceDirectories(DestinationDirectory) then
        RaiseException('Impossible de creer le dossier des lettres : ' + DestinationDirectory);

      if Action = ActionReplace then
        ArchiveExistingLetters(DestinationDirectory);

      if not FindFirst(AddBackslash(SourceDirectory) + '*.odt', FindRec) then
        RaiseException('Aucun modele ODT n''est disponible pour la langue ' + LanguageName + '.');
      try
        repeat
          if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) = 0 then
          begin
            SourcePath := AddBackslash(SourceDirectory) + FindRec.Name;
            BaseFileName := ChangeFileExt(FindRec.Name, '');
            FileName :=
              BaseFileName + '-' + SanitizeFileNamePart(LastNameEdit.Text) + '_' +
              SanitizeFileNamePart(FirstNameEdit.Text) + '.odt';
            DestinationPath := UniqueLetterPath(DestinationDirectory, FileName);
            TemplateNumber := TemplateNumber + 1;
            PersonalizeTemplate(SourcePath, DestinationPath, TemplateNumber);
          end;
        until not FindNext(FindRec);
      finally
        FindClose(FindRec);
      end;
    end;
  end;

  if TotalMissingPlaceholderCount > 0 then
    MsgBox(
      IntToStr(TotalMissingPlaceholderCount) +
        ' champ(s) personnel(s) n''ont pas ete trouves dans les modeles et n''ont donc pas ete pre-instancies.',
      mbInformation,
      MB_OK);
end;

procedure InitializeWizard;
begin
  TemplateLanguages := TStringList.Create;
#for {RegistrationSearchHandle = RegistrationSearchResult = FindFirst(LanguageSearchMask, faDirectory); RegistrationSearchResult; RegistrationSearchResult = FindNext(RegistrationSearchHandle)} EmitLanguageRegistration
#if RegistrationSearchHandle
  #call FindClose(RegistrationSearchHandle)
#endif

  ApplicationsPage := CreateInputDirPage(
    wpSelectDir,
    'Dossier des candidatures',
    'Choisissez le dossier dans lequel enregistrer les candidatures.',
    'Ce dossier contiendra les sous-dossiers de candidatures et le registre candidatures.csv.',
    False,
    '');
  ApplicationsPage.Add('');
  ApplicationsPage.Values[0] :=
    ExpandConstant('{userdocs}\Candidatures');

  LettersDirectoryPage := CreateInputDirPage(
    ApplicationsPage.ID,
    'Dossier des lettres de motivation',
    'Choisissez le dossier des lettres disponibles pour les candidatures.',
    'Chaque langue aura son propre sous-dossier. Les lettres conservees ou creees resteront dans ce dossier.',
    False,
    '');
  LettersDirectoryPage.Add('');
  LettersDirectoryPage.Values[0] :=
    ExpandConstant('{userdocs}\Candidatures\Lettres');

  ActionsPage := CreateCustomPage(
    LettersDirectoryPage.ID,
    'Gestion des lettres par langue',
    'Choisissez quoi faire pour chaque langue selectionnee.');
  ActionList := TNewCheckListBox.Create(ActionsPage);
  ActionList.Parent := ActionsPage.Surface;
  ActionList.Left := 0;
  ActionList.Top := 0;
  ActionList.Width := ActionsPage.SurfaceWidth;
  ActionList.Height := ActionsPage.SurfaceHeight;
  ActionList.Anchors := [akLeft, akTop, akRight, akBottom];
  ActionList.RequireRadioSelection := True;

  PersonalInfoPage := CreateCustomPage(
    ActionsPage.ID,
    'Personnalisation des lettres',
    'Ces informations seront inserees dans les lettres nouvellement creees.');
  FirstNameEdit := TNewEdit.Create(PersonalInfoPage);
  FirstNameEdit.Parent := PersonalInfoPage.Surface;
  FirstNameEdit.Left := 0;
  FirstNameEdit.Top := ScaleY(20);
  FirstNameEdit.Width := PersonalInfoPage.SurfaceWidth;
  FirstNameEdit.Anchors := [akLeft, akTop, akRight];
  FirstNameEdit.MaxLength := 100;
  LastNameEdit := TNewEdit.Create(PersonalInfoPage);
  LastNameEdit.Parent := PersonalInfoPage.Surface;
  LastNameEdit.Left := 0;
  LastNameEdit.Top := ScaleY(80);
  LastNameEdit.Width := PersonalInfoPage.SurfaceWidth;
  LastNameEdit.Anchors := [akLeft, akTop, akRight];
  LastNameEdit.MaxLength := 100;

  with TNewStaticText.Create(PersonalInfoPage) do
  begin
    Parent := PersonalInfoPage.Surface;
    Left := 0;
    Top := 0;
    Caption := 'Prenom';
  end;
  with TNewStaticText.Create(PersonalInfoPage) do
  begin
    Parent := PersonalInfoPage.Surface;
    Left := 0;
    Top := ScaleY(56);
    Caption := 'Nom';
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = ActionsPage.ID then
    PopulateActionsPage;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  I: Integer;
  LettersDirectory: String;
begin
  Result := True;

  if CurPageID = wpSelectComponents then
  begin
    if SelectedLanguageCount = 0 then
    begin
      MsgBox('Selectionnez au moins une langue pour les lettres.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
  end;

  if CurPageID = ApplicationsPage.ID then
  begin
    ApplicationsPage.Values[0] := Trim(ApplicationsPage.Values[0]);
    if not IsAbsoluteWindowsPath(ApplicationsPage.Values[0]) then
    begin
      MsgBox(
        'Choisissez un chemin absolu pour le dossier des candidatures.',
        mbError,
        MB_OK);
      Result := False;
      Exit;
    end;
  end;

  if CurPageID = LettersDirectoryPage.ID then
  begin
    LettersDirectory := Trim(LettersDirectoryPage.Values[0]);
    LettersDirectoryPage.Values[0] := LettersDirectory;
    if not IsAbsoluteWindowsPath(LettersDirectory) then
    begin
      MsgBox(
        'Choisissez un chemin absolu pour le dossier des lettres.',
        mbError,
        MB_OK);
      Result := False;
      Exit;
    end;

    if IsPathWithin(
         AddBackslash(ExpandConstant('{app}')) + GenericLettersDirectory,
         LettersDirectory) or
       IsPathWithin(
         LettersDirectory,
         AddBackslash(ExpandConstant('{app}')) + GenericLettersDirectory) then
    begin
      MsgBox(
        'Le dossier des lettres ne peut pas etre le dossier des modeles generiques ni se trouver dedans.',
        mbError,
        MB_OK);
      Result := False;
      Exit;
    end;
  end;

  if CurPageID = ActionsPage.ID then
  begin
    if not FindLibreOfficeProgramDirectory(LibreOfficeProgramDirectory) then
    begin
      MsgBox(
        'LibreOffice avec son interpreteur Python UNO est requis pour verifier et personnaliser les lettres.',
        mbError,
        MB_OK);
      Result := False;
      Exit;
    end;
    for I := 0 to TemplateLanguages.Count - 1 do
      if WizardIsComponentSelected(LanguageComponentName(TemplateLanguages[I])) and
         (SelectedAction(I) = ActionNone) then
      begin
        MsgBox(
          'Choisissez une action pour chaque langue selectionnee.',
          mbError,
          MB_OK);
        Result := False;
        Exit;
      end;
    if not ConfirmKeepingExistingLetters then
    begin
      Result := False;
      Exit;
    end;
  end;

  if CurPageID = PersonalInfoPage.ID then
  begin
    if Trim(FirstNameEdit.Text) = '' then
    begin
      MsgBox('Saisissez votre prenom.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
    if Trim(LastNameEdit.Text) = '' then
    begin
      MsgBox('Saisissez votre nom.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
  end;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if PageID = ActionsPage.ID then
    Result := SelectedLanguageCount = 0
  else if PageID = PersonalInfoPage.ID then
    Result := not HasNewLettersAction;
end;

procedure CreateConfiguration;
var
  InstallDirectory: String;
  ApplicationsDirectory: String;
  LettersDirectory: String;
  HostExecutablePath: String;
  PlaceholderScriptPath: String;
  LibreOfficeExecutable: String;
  LibreOfficePython: String;
  AvailableLanguagesJson: String;
  ConfigJson: String;
  ManifestJson: String;
  I: Integer;
  FirstLanguage: Boolean;
begin
  InstallDirectory := ExpandConstant('{app}');
  ApplicationsDirectory := ApplicationsPage.Values[0];
  LettersDirectory := LettersDirectoryPage.Values[0];
  HostExecutablePath := AddBackslash(InstallDirectory) + 'GestionCandidaturesHost.exe';
  PlaceholderScriptPath := AddBackslash(InstallDirectory) + 'replace-letter-placeholder.py';
  LibreOfficeExecutable := AddBackslash(LibreOfficeProgramDirectory) + 'soffice.exe';
  LibreOfficePython := AddBackslash(LibreOfficeProgramDirectory) + 'python.exe';

  if (Trim(ApplicationsDirectory) = '') then
    RaiseException('Le dossier des candidatures est obligatoire.');
  if not DirExists(ApplicationsDirectory) and not ForceDirectories(ApplicationsDirectory) then
    RaiseException('Impossible de creer le dossier des candidatures : ' + ApplicationsDirectory);

  AvailableLanguagesJson := '[';
  FirstLanguage := True;
  for I := 0 to TemplateLanguages.Count - 1 do
    if WizardIsComponentSelected(LanguageComponentName(TemplateLanguages[I])) then
    begin
      if not FirstLanguage then
        AvailableLanguagesJson := AvailableLanguagesJson + ', ';
      AvailableLanguagesJson :=
        AvailableLanguagesJson + '"' + JsonEscape(TemplateLanguages[I]) + '"';
      FirstLanguage := False;
    end;
  AvailableLanguagesJson := AvailableLanguagesJson + ']';

  ConfigJson :=
    '{' + #13#10 +
    '  "applicationsDirectory": "' + JsonEscape(ApplicationsDirectory) + '",' + #13#10 +
    '  "letterTemplatesDirectory": "' + JsonEscape(LettersDirectory) + '",' + #13#10 +
    '  "availableLetterLanguages": ' + AvailableLanguagesJson + ',' + #13#10 +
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
    if HasNewLettersAction then
      CreateActiveLetters;
    CreateConfiguration;
  end;
end;