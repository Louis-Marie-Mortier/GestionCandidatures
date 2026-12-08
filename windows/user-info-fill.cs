using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

[DataContract]
public sealed class UserInfo
{
    [DataMember(Name = "firstName")]
    public string FirstName { get; set; }

    [DataMember(Name = "lastName")]
    public string LastName { get; set; }

    [DataMember(Name = "address")]
    public string Address { get; set; }

    [DataMember(Name = "postalCode")]
    public string PostalCode { get; set; }

    [DataMember(Name = "city")]
    public string City { get; set; }

    [DataMember(Name = "phoneNumber")]
    public string PhoneNumber { get; set; }

    [DataMember(Name = "emailAddress")]
    public string EmailAddress { get; set; }

    [DataMember(Name = "cultureName")]
    public string CultureName { get; set; }
}

public sealed class UserInfoFill : Form
{
    private const string GenericLettersDirectoryName = "LettresGeneriques";

    private readonly TextBox firstNameTextBox;
    private readonly TextBox lastNameTextBox;
    private readonly TextBox addressTextBox;
    private readonly TextBox postalCodeTextBox;
    private readonly TextBox cityTextBox;
    private readonly TextBox phoneNumberTextBox;
    private readonly TextBox emailAddressTextBox;
    private readonly ComboBox cultureComboBox;
    private readonly Label cultureLabel;
    private readonly Button applyButton;
    private readonly Label statusLabel;
    private NativeConfig nativeConfig;

    public UserInfoFill()
    {
        Text = "Informations personnelles";
        ClientSize = new Size(600, 430);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        TableLayoutPanel fieldsLayout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Dock = DockStyle.Top,
            RowCount = 8
        };
        fieldsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        fieldsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70));
        for (int row = 0; row < fieldsLayout.RowCount; row++)
        {
            fieldsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        cultureLabel = new Label
        {
            Anchor = AnchorStyles.Left,
            AutoSize = true,
            Text = "Culture"
        };
        fieldsLayout.Controls.Add(cultureLabel, 0, 0);
        cultureComboBox = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            FormattingEnabled = true
        };
        cultureComboBox.Format += delegate(object sender, ListControlConvertEventArgs args)
        {
            CultureInfo culture = args.ListItem as CultureInfo;
            if (culture != null)
            {
                args.Value = culture.NativeName + " [" + culture.Name + "]";
            }
        };
        fieldsLayout.Controls.Add(cultureComboBox, 1, 0);

        firstNameTextBox = AddTextField(fieldsLayout, 1, "Prénom");
        lastNameTextBox = AddTextField(fieldsLayout, 2, "Nom");
        addressTextBox = AddTextField(fieldsLayout, 3, "Adresse (facultatif)");
        postalCodeTextBox = AddTextField(fieldsLayout, 4, "Code postal (facultatif)");
        cityTextBox = AddTextField(fieldsLayout, 5, "Ville (facultatif)");
        phoneNumberTextBox = AddTextField(fieldsLayout, 6, "Téléphone (facultatif)");
        emailAddressTextBox = AddTextField(fieldsLayout, 7, "Adresse électronique (facultatif)");

        FlowLayoutPanel buttonsPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Top,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };
        Button saveButton = new Button
        {
            AutoSize = true,
            Text = "Enregistrer"
        };
        saveButton.Click += SaveUserInfo;

        applyButton = new Button
        {
            AutoSize = true,
            Text = "Pré-instancier les modèles installés"
        };
        applyButton.Click += PreinstantiateInstalledTemplates;
        buttonsPanel.Controls.Add(saveButton);
        buttonsPanel.Controls.Add(applyButton);

        statusLabel = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Text = ""
        };

        TableLayoutPanel mainLayout = new TableLayoutPanel
        {
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            RowCount = 3
        };
        mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        mainLayout.Controls.Add(fieldsLayout, 0, 0);
        mainLayout.Controls.Add(buttonsPanel, 0, 1);
        mainLayout.Controls.Add(statusLabel, 0, 2);
        Controls.Add(mainLayout);

        firstNameTextBox.Text = Environment.UserName;
        try
        {
            nativeConfig = LoadNativeConfig();
        }
        catch (Exception exception)
        {
            applyButton.Enabled = false;
            ShowError("Le préremplissage est indisponible : " + exception.Message);
        }

        InitializeCultures();
        LoadUserInfo();
    }

    private static TextBox AddTextField(
        TableLayoutPanel layout,
        int row,
        string labelText)
    {
        layout.Controls.Add(new Label
        {
            Anchor = AnchorStyles.Left,
            AutoSize = true,
            Text = labelText
        }, 0, row);
        TextBox textBox = new TextBox { Dock = DockStyle.Fill };
        layout.Controls.Add(textBox, 1, row);
        return textBox;
    }

    private void InitializeCultures()
    {
        List<CultureInfo> cultures = new List<CultureInfo>();
        string genericLettersDirectory = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory,
            GenericLettersDirectoryName);
        if (Directory.Exists(genericLettersDirectory))
        {
            HashSet<string> cultureNames = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            foreach (string cultureDirectory in Directory.GetDirectories(
                genericLettersDirectory))
            {
                if (Directory.GetFiles(
                    cultureDirectory,
                    "*.odt",
                    SearchOption.TopDirectoryOnly).Length == 0)
                {
                    continue;
                }

                CultureInfo culture;
                try
                {
                    culture = CultureInfo.GetCultureInfo(
                        Path.GetFileName(cultureDirectory));
                    if (culture.IsNeutralCulture)
                    {
                        continue;
                    }
                    new RegionInfo(culture.Name);
                }
                catch (ArgumentException)
                {
                    continue;
                }

                if (cultureNames.Add(culture.Name))
                {
                    cultures.Add(culture);
                }
            }
        }

        if (cultures.Count == 0)
        {
            cultures.Add(CultureInfo.GetCultureInfo("fr-FR"));
        }

        cultures.Sort(delegate(CultureInfo left, CultureInfo right)
        {
            return String.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        });
        foreach (CultureInfo culture in cultures)
        {
            cultureComboBox.Items.Add(culture);
        }

        cultureLabel.Visible = cultures.Count > 1;
        cultureComboBox.Visible = cultures.Count > 1;

        CultureInfo preferredCulture = cultures.Find(
            culture => String.Equals(
                culture.Name,
                CultureInfo.CurrentCulture.Name,
                StringComparison.OrdinalIgnoreCase));
        if (preferredCulture == null)
        {
            preferredCulture = cultures.Find(
                culture => String.Equals(
                    culture.Name,
                    "fr-FR",
                    StringComparison.OrdinalIgnoreCase));
        }
        cultureComboBox.SelectedItem = preferredCulture ?? cultures[0];
    }

    private void SelectCulture(string cultureName)
    {
        if (String.IsNullOrWhiteSpace(cultureName))
        {
            return;
        }

        foreach (object item in cultureComboBox.Items)
        {
            CultureInfo culture = item as CultureInfo;
            if (culture != null &&
                String.Equals(culture.Name, cultureName, StringComparison.OrdinalIgnoreCase))
            {
                cultureComboBox.SelectedItem = culture;
                return;
            }
        }
    }

    [STAThread]
    public static int Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new UserInfoFill());
        return 0;
    }

    private void LoadUserInfo()
    {
        string path = GetUserInfoPath();
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            DataContractJsonSerializer serializer =
                new DataContractJsonSerializer(typeof(UserInfo));
            using (FileStream stream = File.OpenRead(path))
            {
                UserInfo userInfo = serializer.ReadObject(stream) as UserInfo;
                if (userInfo == null)
                {
                    throw new InvalidDataException("Le fichier d'informations personnelles est invalide.");
                }

                firstNameTextBox.Text = String.IsNullOrWhiteSpace(userInfo.FirstName)
                    ? Environment.UserName
                    : userInfo.FirstName;
                lastNameTextBox.Text = userInfo.LastName ?? "";
                addressTextBox.Text = userInfo.Address ?? "";
                postalCodeTextBox.Text = userInfo.PostalCode ?? "";
                cityTextBox.Text = userInfo.City ?? "";
                phoneNumberTextBox.Text = userInfo.PhoneNumber ?? "";
                emailAddressTextBox.Text = userInfo.EmailAddress ?? "";
                SelectCulture(userInfo.CultureName);
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                "Impossible de lire les informations personnelles : " + exception.Message,
                "Erreur",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void SaveUserInfo(object sender, EventArgs eventArgs)
    {
        UserInfo userInfo;
        if (!TryGetUserInfo(out userInfo))
        {
            return;
        }

        try
        {
            SaveUserInfo(userInfo);
            statusLabel.Text = "Informations enregistrées.";
        }
        catch (Exception exception)
        {
            ShowError("Impossible d'enregistrer les informations : " + exception.Message);
        }
    }

    private async void PreinstantiateInstalledTemplates(object sender, EventArgs eventArgs)
    {
        UserInfo userInfo;
        if (!TryGetUserInfo(out userInfo))
        {
            return;
        }

        if (nativeConfig == null)
        {
            ShowError("La pré-instanciation est indisponible : configuration absente.");
            return;
        }

        List<string> templates = new List<string>();
        try
        {
            string genericLettersDirectory = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                GenericLettersDirectoryName);
            if (!Directory.Exists(genericLettersDirectory))
            {
                ShowError("Les modèles génériques installés sont introuvables.");
                return;
            }

            foreach (string cultureDirectory in Directory.GetDirectories(genericLettersDirectory))
            {
                CultureInfo culture;
                try
                {
                    culture = CultureInfo.GetCultureInfo(Path.GetFileName(cultureDirectory));
                    if (culture.IsNeutralCulture)
                    {
                        continue;
                    }
                    new RegionInfo(culture.Name);
                }
                catch (ArgumentException)
                {
                    continue;
                }

                templates.AddRange(Directory.GetFiles(
                    cultureDirectory,
                    "*.odt",
                    SearchOption.TopDirectoryOnly));
            }
        }
        catch (Exception exception)
        {
            ShowError("Impossible de lire les modèles génériques installés : " +
                exception.Message);
            return;
        }

        if (templates.Count == 0)
        {
            ShowError("Aucun modèle générique ODT installé n'a été trouvé.");
            return;
        }

        if (String.IsNullOrWhiteSpace(nativeConfig.LetterTemplatesDirectory))
        {
            ShowError("Le dossier des lettres actives n'est pas configuré.");
            return;
        }

        applyButton.Enabled = false;
        statusLabel.Text = "Pré-instanciation des modèles installés...";
        try
        {
            SaveUserInfo(userInfo);
            int completedCount = 0;
            int missingPlaceholderCount = 0;
            List<string> failures = new List<string>();

            foreach (string templatePath in templates)
            {
                string cultureName = Path.GetFileName(
                    Path.GetDirectoryName(templatePath));
                string destinationDirectory = Path.Combine(
                    nativeConfig.LetterTemplatesDirectory,
                    cultureName);
                string temporaryPath = null;
                try
                {
                    Directory.CreateDirectory(destinationDirectory);
                    string destinationPath = GetUniqueDestinationPath(
                        destinationDirectory,
                        GetPersonalizedFileName(templatePath, userInfo));
                    temporaryPath = Path.Combine(
                        destinationDirectory,
                        "." + Guid.NewGuid().ToString("N") + ".tmp.odt");
                    File.Copy(templatePath, temporaryPath, false);
                    missingPlaceholderCount += await RunPlaceholderScript(
                        temporaryPath,
                        userInfo);
                    File.Move(temporaryPath, destinationPath);
                    temporaryPath = null;
                    completedCount++;
                }
                catch (Exception exception)
                {
                    failures.Add(Path.GetFileName(templatePath) + " [" + cultureName + "] : " +
                        exception.Message);
                    if (temporaryPath != null && File.Exists(temporaryPath))
                    {
                        try
                        {
                            File.Delete(temporaryPath);
                        }
                        catch (Exception cleanupException)
                        {
                            failures[failures.Count - 1] +=
                                " (nettoyage temporaire impossible : " +
                                cleanupException.Message + ")";
                        }
                    }
                }
            }

            statusLabel.Text = completedCount + " modèle(s) pré-instancié(s)." +
                (missingPlaceholderCount > 0
                    ? " Champs obligatoires absents : " + missingPlaceholderCount + "."
                    : "");
            if (failures.Count > 0)
            {
                ShowError(
                    completedCount + " modèle(s) pré-instancié(s), " +
                    failures.Count + " échec(s) :\r\n\r\n" +
                    String.Join("\r\n", failures));
            }
        }
        catch (Exception exception)
        {
            ShowError("Impossible de pré-instancier les modèles : " + exception.Message);
        }
        finally
        {
            applyButton.Enabled = true;
        }
    }

    private static string GetPersonalizedFileName(string templatePath, UserInfo userInfo)
    {
        string fileName = Path.GetFileNameWithoutExtension(templatePath).Split('-')[0] +
            "-" + SanitizeFileNamePart(userInfo.LastName) +
            "_" + SanitizeFileNamePart(userInfo.FirstName) +
            Path.GetExtension(templatePath);
        return fileName;
    }

    private static string GetUniqueDestinationPath(string directory, string fileName)
    {
        string baseName = Path.GetFileNameWithoutExtension(fileName);
        string extension = Path.GetExtension(fileName);
        string candidate = Path.Combine(directory, fileName);
        int suffix = 2;
        while (File.Exists(candidate) || Directory.Exists(candidate))
        {
            candidate = Path.Combine(
                directory,
                baseName + " (" + suffix + ")" + extension);
            suffix++;
        }
        return candidate;
    }

    private static string SanitizeFileNamePart(string value)
    {
        StringBuilder safeValue = new StringBuilder();
        char[] invalidCharacters = Path.GetInvalidFileNameChars();
        foreach (char character in value)
        {
            bool invalid = Array.IndexOf(invalidCharacters, character) >= 0 ||
                character < 32 ||
                "<>:\"/\\|?*".IndexOf(character) >= 0;
            safeValue.Append(invalid ? '_' : character);
        }

        string result = safeValue.ToString().Trim().TrimEnd('.', ' ');
        return result.Length == 0 ? "Inconnu" : result;
    }

    private bool TryGetUserInfo(out UserInfo userInfo)
    {
        userInfo = new UserInfo
        {
            FirstName = firstNameTextBox.Text.Trim(),
            LastName = lastNameTextBox.Text.Trim(),
            Address = addressTextBox.Text.Trim(),
            PostalCode = postalCodeTextBox.Text.Trim(),
            City = cityTextBox.Text.Trim(),
            PhoneNumber = phoneNumberTextBox.Text.Trim(),
            EmailAddress = emailAddressTextBox.Text.Trim()
        };

        if (String.IsNullOrWhiteSpace(userInfo.FirstName) ||
            String.IsNullOrWhiteSpace(userInfo.LastName))
        {
            MessageBox.Show(
                this,
                "Veuillez renseigner le prénom et le nom.",
                "Informations requises",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return false;
        }

        CultureInfo selectedCulture = cultureComboBox.SelectedItem as CultureInfo;
        if (selectedCulture == null)
        {
            MessageBox.Show(
                this,
                "Veuillez choisir une culture.",
                "Culture requise",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return false;
        }
        userInfo.CultureName = selectedCulture.Name;

        return true;
    }

    private static void SaveUserInfo(UserInfo userInfo)
    {
        string path = GetUserInfoPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path));

        DataContractJsonSerializer serializer =
            new DataContractJsonSerializer(typeof(UserInfo));
        using (FileStream stream = File.Create(path))
        {
            serializer.WriteObject(stream, userInfo);
        }
    }

    private static string GetUserInfoPath()
    {
        string applicationData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(applicationData, "GestionCandidatures", "user-info.json");
    }

    private async Task<int> RunPlaceholderScript(string documentPath, UserInfo userInfo)
    {
        if (nativeConfig == null)
        {
            throw new InvalidOperationException("La configuration du host n'est pas disponible.");
        }

        RegionInfo region = new RegionInfo(userInfo.CultureName);
        List<string> arguments = new List<string>
        {
            QuoteArgument(nativeConfig.PlaceholderScript),
            "--executable",
            QuoteArgument(nativeConfig.LibreOfficeExecutable),
            "--document",
            QuoteArgument(documentPath),
            "--first-name",
            QuoteArgument(userInfo.FirstName),
            "--last-name",
            QuoteArgument(userInfo.LastName),
            "--country",
            QuoteArgument(region.NativeName)
        };
        AddOptionalArgument(arguments, "--address", userInfo.Address);
        AddOptionalArgument(arguments, "--postal-code", userInfo.PostalCode);
        AddOptionalArgument(arguments, "--city", userInfo.City);
        AddOptionalArgument(arguments, "--phone-number", userInfo.PhoneNumber);
        AddOptionalArgument(arguments, "--email-address", userInfo.EmailAddress);

        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = nativeConfig.LibreOfficePython,
            Arguments = String.Join(" ", arguments),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using (Process process = new Process { StartInfo = startInfo })
        {
            if (!process.Start())
            {
                throw new InvalidOperationException("Le script de préremplissage n'a pas démarré.");
            }

            Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
            Task<string> errorTask = process.StandardError.ReadToEndAsync();
            await Task.Run(delegate { process.WaitForExit(); });

            string output = await outputTask;
            string error = await errorTask;
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    String.IsNullOrWhiteSpace(error) ? output.Trim() : error.Trim());
            }

            int missingPlaceholders;
            if (!Int32.TryParse(
                output.Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out missingPlaceholders))
            {
                throw new InvalidDataException(
                    "Le script n'a pas renvoyé le nombre de champs manquants attendu.");
            }

            return missingPlaceholders;
        }
    }

    private static void AddOptionalArgument(
        List<string> arguments,
        string argumentName,
        string value)
    {
        if (String.IsNullOrWhiteSpace(value))
        {
            return;
        }

        arguments.Add(argumentName);
        arguments.Add(QuoteArgument(value));
    }

    private static NativeConfig LoadNativeConfig()
    {
        string appDataDirectory = Environment.GetEnvironmentVariable("APPDATA");
        if (String.IsNullOrWhiteSpace(appDataDirectory))
        {
            appDataDirectory = Environment.GetFolderPath(
                Environment.SpecialFolder.ApplicationData);
        }

        string configPath = Path.Combine(
            appDataDirectory,
            "GestionCandidatures",
            "config.json");
        if (!File.Exists(configPath))
        {
            throw new FileNotFoundException(
                "Le fichier de configuration est introuvable. Relancez l'installateur.",
                configPath);
        }

        DataContractJsonSerializer serializer =
            new DataContractJsonSerializer(typeof(NativeConfig));
        NativeConfig config;
        using (FileStream stream = File.OpenRead(configPath))
        {
            config = serializer.ReadObject(stream) as NativeConfig;
        }

        if (config == null)
        {
            throw new InvalidDataException("Le fichier de configuration est invalide.");
        }

        ValidateConfiguredFile(config.LibreOfficePython, "libreOfficePython");
        ValidateConfiguredFile(config.LibreOfficeExecutable, "libreOfficeExecutable");
        ValidateConfiguredFile(config.PlaceholderScript, "placeholderScript");
        return config;
    }

    private static void ValidateConfiguredFile(string path, string settingName)
    {
        if (String.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new FileNotFoundException(
                "Le fichier configuré pour " + settingName + " est introuvable.",
                path);
        }
    }

    private static string QuoteArgument(string value)
    {
        StringBuilder quoted = new StringBuilder();
        quoted.Append('"');
        int backslashCount = 0;

        foreach (char character in value)
        {
            if (character == '\\')
            {
                backslashCount++;
            }
            else if (character == '"')
            {
                quoted.Append('\\', backslashCount * 2 + 1);
                quoted.Append('"');
                backslashCount = 0;
            }
            else
            {
                quoted.Append('\\', backslashCount);
                quoted.Append(character);
                backslashCount = 0;
            }
        }

        quoted.Append('\\', backslashCount * 2);
        quoted.Append('"');
        return quoted.ToString();
    }

    private void ShowError(string message)
    {
        statusLabel.Text = message;
        MessageBox.Show(
            this,
            message,
            "Erreur",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}
