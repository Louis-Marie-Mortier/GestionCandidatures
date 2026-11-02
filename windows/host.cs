using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

[DataContract]
public sealed class NativeRequest
{
    [DataMember(Name = "title")]
    public string Title;

    [DataMember(Name = "html")]
    public string Html;

    [DataMember(Name = "url")]
    public string Url;
}

[DataContract]
public sealed class NativeConfig
{
    [DataMember(Name = "applicationsDirectory")]
    public string ApplicationsDirectory;

    [DataMember(Name = "letterTemplate")]
    public string LetterTemplate;

    [DataMember(Name = "libreOfficePython")]
    public string LibreOfficePython;

    [DataMember(Name = "libreOfficeExecutable")]
    public string LibreOfficeExecutable;

    [DataMember(Name = "placeholderScript")]
    public string PlaceholderScript;

}

[DataContract]
public sealed class NativeResponse
{
    [DataMember(Name = "ok")]
    public bool Ok;

    [DataMember(Name = "folderName", EmitDefaultValue = false)]
    public string FolderName;

    [DataMember(Name = "jobBoardName", EmitDefaultValue = false)]
    public string JobBoardName;

    [DataMember(Name = "error", EmitDefaultValue = false)]
    public string Error;

    [DataMember(Name = "duplicate")]
    public bool Duplicate;

    [DataMember(Name = "cancelled")]
    public bool Cancelled;
}

[DataContract]
public sealed class CandidatureMetadata
{
    [DataMember(Name = "url")]
    public string Url;

    [DataMember(Name = "siteEmploi", EmitDefaultValue = false)]
    public string SiteEmploi;

    [DataMember(Name = "entreprise", EmitDefaultValue = false)]
    public string Entreprise;

    [DataMember(Name = "lieu", EmitDefaultValue = false)]
    public string Lieu;

    [DataMember(Name = "intitulePoste", EmitDefaultValue = false)]
    public string IntitulePoste;
}

public sealed class ApplicationRecord
{
    public string FolderName;
    public string DateDownloaded;
    public string Url;
    public string SiteEmploi;
    public string Entreprise;
    public string Lieu;
    public string IntitulePoste;
}

public static class NativeHost
{
    private const int MaxMessageLength = 67108864;
    private const string CsvHeader = "dossier;date de telechargement;url;site d'emploi;entreprise;lieu;intitule du poste";

    [STAThread]
    public static int Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        Stream input = Console.OpenStandardInput();
        Stream output = Console.OpenStandardOutput();

        while (true)
        {
            byte[] payload;
            if (!ReadMessage(input, out payload))
            {
                return 0;
            }

            NativeResponse response;
            try
            {
                NativeRequest request = Deserialize<NativeRequest>(payload);
                response = SaveApplication(request);
            }
            catch (Exception exception)
            {
                response = new NativeResponse
                {
                    Ok = false,
                    Error = exception.Message
                };
            }

            WriteMessage(output, response);
        }
    }

    private static bool ReadMessage(Stream input, out byte[] payload)
    {
        byte[] header = new byte[4];
        int firstByte = input.ReadByte();
        if (firstByte < 0)
        {
            payload = null;
            return false;
        }

        header[0] = (byte)firstByte;
        ReadExactly(input, header, 1, 3);
        uint length = BitConverter.ToUInt32(header, 0);
        if (length > MaxMessageLength)
        {
            throw new InvalidDataException("La page depasse la taille maximale autorisee.");
        }

        payload = new byte[(int)length];
        ReadExactly(input, payload, 0, payload.Length);
        return true;
    }

    private static void ReadExactly(Stream input, byte[] buffer, int offset, int count)
    {
        while (count > 0)
        {
            int read = input.Read(buffer, offset, count);
            if (read == 0)
            {
                throw new EndOfStreamException("Message Native Messaging incomplet.");
            }
            offset += read;
            count -= read;
        }
    }

    private static void WriteMessage(Stream output, NativeResponse response)
    {
        byte[] payload = Serialize(response);
        byte[] header = BitConverter.GetBytes((uint)payload.Length);
        output.Write(header, 0, header.Length);
        output.Write(payload, 0, payload.Length);
        output.Flush();
    }

    private static T Deserialize<T>(byte[] payload)
    {
        DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
        using (MemoryStream stream = new MemoryStream(payload))
        {
            return (T)serializer.ReadObject(stream);
        }
    }

    private static byte[] Serialize<T>(T value)
    {
        DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
        using (MemoryStream stream = new MemoryStream())
        {
            serializer.WriteObject(stream, value);
            return stream.ToArray();
        }
    }

    private static NativeResponse SaveApplication(NativeRequest request)
    {
        if (request == null || String.IsNullOrWhiteSpace(request.Html))
        {
            throw new InvalidDataException("Firefox n'a fourni aucun contenu HTML.");
        }

        string appDataDirectory = Environment.GetEnvironmentVariable("APPDATA");
        if (String.IsNullOrWhiteSpace(appDataDirectory))
        {
            appDataDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }
        string configPath = Path.Combine(appDataDirectory, "GestionCandidatures", "config.json");
        if (!File.Exists(configPath))
        {
            throw new FileNotFoundException("Configuration absente. Relancez windows\\install.ps1.");
        }

        NativeConfig config;
        using (FileStream stream = File.OpenRead(configPath))
        {
            config = Deserialize<NativeConfig>(ReadAll(stream));
        }

        if (config == null || String.IsNullOrWhiteSpace(config.ApplicationsDirectory))
        {
            throw new InvalidDataException("Le dossier des candidatures n'est pas configure.");
        }

        if (String.IsNullOrWhiteSpace(config.LetterTemplate) || !File.Exists(config.LetterTemplate))
        {
            throw new FileNotFoundException("Le modele de lettre configure est introuvable.");
        }

        Uri pageUri;
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out pageUri) ||
            (pageUri.Scheme != Uri.UriSchemeHttp && pageUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidDataException("Firefox n'a pas fourni une URL HTTP ou HTTPS valide.");
        }

        string normalizedUrl = pageUri.AbsoluteUri;
        string title = GetSafeName(request.Title);
        string folderName = null;
        string folderPath = null;
        string jobBoardName = null;
        string companyName = null;
        string localisation = null;
        string jobTitle = null;
        string metadataPath = null;
        CandidatureMetadata metadata = null;
        using (Mutex mutex = new Mutex(false, @"Local\GestionCandidatures.UrlIndex"))
        {
            bool ownsMutex = false;
            try
            {
                try
                {
                    ownsMutex = mutex.WaitOne();
                }
                catch (AbandonedMutexException)
                {
                    ownsMutex = true;
                }

                List<ApplicationRecord> knownApplications = ReadKnownApplications(config.ApplicationsDirectory);
                ApplicationRecord existingApplication = FindExistingCandidature(knownApplications, normalizedUrl);
                if (existingApplication != null)
                {
                    return new NativeResponse
                    {
                        Ok = true,
                        Duplicate = true,
                        FolderName = existingApplication.FolderName
                    };
                }
                DateTime downloadedAt = DateTime.Now;
                string timestamp = downloadedAt.ToString("yyyy-MM-dd_HH-mm-ss");
                string baseFolderName = timestamp + " - " + title;
                List<string> knownJobBoards = GetKnownJobBoards(knownApplications);
                List<string> knownCompanies = GetKnownCompanies(knownApplications);
                using (SelectionForm form = new SelectionForm(
                    pageUri,
                    knownJobBoards,
                    GetSuggestedJobBoard(pageUri, knownApplications),
                    knownCompanies,
                    GetSuggestedCompany(request.Html, knownCompanies),
                    ExtractJobTitle(request.Html),
                    baseFolderName))
                {
                    if (form.ShowDialog() != DialogResult.OK)
                    {
                        return new NativeResponse { Cancelled = true };
                    }
                    jobBoardName = form.JobBoardName;
                    companyName = form.CompanyValue;
                    localisation = form.Localisation;
                    jobTitle = form.JobTitle;
                    baseFolderName = form.FolderName;
                }

                folderName = baseFolderName;
                string applicationsRoot = EnsureTrailingSeparator(config.ApplicationsDirectory);
                folderPath = Path.GetFullPath(Path.Combine(applicationsRoot, folderName));
                if (!String.Equals(
                    EnsureTrailingSeparator(Path.GetDirectoryName(folderPath)),
                    applicationsRoot,
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("Le nom du dossier doit rester directement dans le dossier des candidatures.");
                }
                int suffix = 2;
                while (Directory.Exists(folderPath) || File.Exists(folderPath))
                {
                    string suffixText = " (" + suffix + ")";
                    if (baseFolderName.Length + suffixText.Length > 255)
                    {
                        throw new IOException(
                            "Un dossier portant ce nom existe deja et le suffixe depasserait la limite de 255 caracteres.");
                    }
                    folderName = baseFolderName + suffixText;
                    folderPath = Path.GetFullPath(Path.Combine(applicationsRoot, folderName));
                    suffix++;
                }

                try
                {
                    Directory.CreateDirectory(folderPath);
                    string pagePath = Path.Combine(folderPath, title + ".html");
                    string letterPath = Path.Combine(folderPath, Path.GetFileName(config.LetterTemplate));
                    File.WriteAllText(pagePath, request.Html, new UTF8Encoding(false));
                    File.Copy(config.LetterTemplate, letterPath);
                    ReplaceLetterPlaceholders(
                        letterPath,
                        config,
                        companyName,
                        localisation,
                        jobTitle);

                    FileAttributes attributes = File.GetAttributes(letterPath);
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(letterPath, attributes & ~FileAttributes.ReadOnly);
                    }

                    metadata = new CandidatureMetadata
                    {
                        Url = normalizedUrl,
                        SiteEmploi = jobBoardName,
                        Entreprise = companyName,
                        Lieu = localisation,
                        IntitulePoste = jobTitle
                    };
                    metadataPath = Path.Combine(folderPath, "candidature.json");

                    AppendCentralCsv(
                        config.ApplicationsDirectory,
                        knownApplications,
                        new ApplicationRecord
                        {
                            FolderName = folderName,
                            DateDownloaded = downloadedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                            Url = normalizedUrl,
                            SiteEmploi = jobBoardName,
                            Entreprise = companyName,
                            Lieu = localisation,
                            IntitulePoste = jobTitle
                        });
                }
                catch (Exception saveException)
                {
                    if (Directory.Exists(folderPath))
                    {
                        try
                        {
                            Directory.Delete(folderPath, true);
                        }
                        catch (Exception cleanupException)
                        {
                            throw new IOException(
                                saveException.Message + " Le dossier partiellement cree n'a pas pu etre supprime : " +
                                cleanupException.Message,
                                saveException);
                        }
                    }
                    throw;
                }
            }
            finally
            {
                if (ownsMutex)
                {
                    mutex.ReleaseMutex();
                }
            }
        }

        try
        {
            WriteJson(metadataPath, metadata);
        }
        catch (Exception exception)
        {
            throw new IOException(
                "La candidature a ete enregistree dans candidatures.csv et son dossier a ete cree, " +
                "mais le fichier de sauvegarde candidature.json n'a pas pu etre ecrit : " +
                exception.Message,
                exception);
        }

        return new NativeResponse
        {
            Ok = true,
            FolderName = folderName,
            JobBoardName = jobBoardName
        };
    }

    private static List<ApplicationRecord> ReadKnownApplications(string applicationsDirectory)
    {
        List<ApplicationRecord> applications = new List<ApplicationRecord>();
        string csvPath = Path.Combine(applicationsDirectory, "candidatures.csv");
        if (File.Exists(csvPath))
        {
            string content;
            using (StreamReader reader = new StreamReader(csvPath, Encoding.UTF8, true))
            {
                content = reader.ReadToEnd();
            }

            List<string[]> rows = ParseCsv(content);
            if (rows.Count == 0 || string.Join(";", rows[0]) != CsvHeader)
            {
                throw new InvalidDataException("L'en-tete du fichier candidatures.csv est invalide.");
            }

            for (int index = 1; index < rows.Count; index++)
            {
                if (rows[index].Length != rows[0].Length)
                {
                    throw new InvalidDataException(
                        "La ligne " + (index + 1) + " du fichier candidatures.csv est invalide.");
                }
                else
                {   
                    applications.Add(new ApplicationRecord
                    {
                        FolderName = rows[index][0],
                        DateDownloaded = rows[index][1],
                        Url = rows[index][2],
                        SiteEmploi = rows[index][3],
                        Entreprise = rows[index][4],
                        Lieu = rows[index][5],
                        IntitulePoste = rows[index][6]
                    });
                }
            }
        }

        return applications;
    }

    private static List<string> GetKnownJobBoards(List<ApplicationRecord> applications)
    {
        List<string> jobBoards = new List<string>();
        foreach (ApplicationRecord application in applications)
        {
            string jobBoard = (application.SiteEmploi ?? "").Trim();
            if (jobBoard.Length > 0 && !ContainsIgnoreCase(jobBoards, jobBoard))
            {
                jobBoards.Add(jobBoard);
            }
        }
        jobBoards.Sort(StringComparer.CurrentCultureIgnoreCase);
        return jobBoards;
    }

    private static List<string> GetKnownCompanies(List<ApplicationRecord> applications)
    {
        List<string> companies = new List<string>();
        foreach (ApplicationRecord application in applications)
        {
            string company = (application.Entreprise ?? "").Trim();
            if (company.Length > 0 && !ContainsIgnoreCase(companies, company))
            {
                companies.Add(company);
            }
        }
        companies.Sort(StringComparer.CurrentCultureIgnoreCase);
        return companies;
    }

    private static string GetSuggestedJobBoard(Uri requestedUri, List<ApplicationRecord> applications)
    {
        string requestedHost = NormalizeHost(requestedUri.Host);
        List<string> matchingJobBoards = new List<string>();
        foreach (ApplicationRecord application in applications)
        {
            Uri storedUri;
            if (!String.IsNullOrWhiteSpace(application.SiteEmploi) &&
                Uri.TryCreate(application.Url, UriKind.Absolute, out storedUri) &&
                String.Equals(requestedHost, NormalizeHost(storedUri.Host), StringComparison.OrdinalIgnoreCase) &&
                !ContainsIgnoreCase(matchingJobBoards, application.SiteEmploi.Trim()))
            {
                matchingJobBoards.Add(application.SiteEmploi.Trim());
            }
        }
        if (matchingJobBoards.Count == 1)
        {
            return matchingJobBoards[0];
        }
        return requestedHost;
    }

    private static string NormalizeHost(string host)
    {
        string normalized = (host ?? "").Trim().ToLowerInvariant();
        if (normalized.StartsWith("www.", StringComparison.Ordinal))
        {
            normalized = normalized.Substring(4);
        }
        if (normalized.Contains("."))
        {
            normalized = normalized.Substring(0, normalized.LastIndexOf('.'));
        }
        return normalized;
    }

    private static bool ContainsIgnoreCase(List<string> values, string requested)
    {
        foreach (string value in values)
        {
            if (String.Equals(value, requested, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static string GetSuggestedCompany(string htmlContent, List<string> companies)
    {
        string suggestedCompany = null;
        int maxCount = 0;
        foreach (string company in companies)
        {
            if (company.Length > 0)
            {
                MatchCollection occurrences = Regex.Matches(htmlContent,
                    CompanyNameRegex(company),
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (occurrences.Count > maxCount)
                {
                    maxCount = occurrences.Count;
                    suggestedCompany = company;
                }
            }
        }
        return suggestedCompany;
    }

    private static string CompanyNameRegex(string companyName)
    {
        string[] words = companyName.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        for (int index = 0; index < words.Length; index++)
        {
            words[index] = Regex.Escape(words[index])
                .Replace("é", "[ée]")
                .Replace("è", "[èe]")
                .Replace("à", "[àa]");
        }
        return String.Join(@"[\s._-]?", words);
    }

    private static void AppendCentralCsv(
        string applicationsDirectory,
        List<ApplicationRecord> existingApplications,
        ApplicationRecord newRecord)
    {
        string csvPath = Path.Combine(applicationsDirectory, "candidatures.csv");
        string content = CsvHeader + Environment.NewLine;
        foreach (ApplicationRecord application in existingApplications)
        {
            content = AddCsvLine(content, new string[]
            {
                application.FolderName ?? "",
                application.DateDownloaded ?? "",
                application.Url,
                application.SiteEmploi ?? "",
                application.Entreprise ?? "",
                application.Lieu ?? "",
                application.IntitulePoste ?? ""
            });
        }

        content = AddCsvLine(content, new string[]
        {
            newRecord.FolderName,
            newRecord.DateDownloaded,
            newRecord.Url,
            newRecord.SiteEmploi,
            newRecord.Entreprise,
            newRecord.Lieu,
            newRecord.IntitulePoste
        });
        WriteTextAtomically(csvPath, content);
    }

    private static string ExtractJobTitle(string html)
    {
        Match structuredTitle = Regex.Match(
            html,
            "\"jobTitle\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"",
            RegexOptions.IgnoreCase);
        if (structuredTitle.Success)
        {
            string title = CleanExtractedTitle(DecodeJsonString(structuredTitle.Groups[1].Value));
            if (title.Length > 0)
            {
                return title;
            }
        }

        Match heading = Regex.Match(
            html,
            "<h1\\b[^>]*>(.*?)</h1\\s*>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (heading.Success)
        {
            string title = CleanExtractedTitle(Regex.Replace(heading.Groups[1].Value, "<[^>]+>", " "));
            if (title.Length > 0)
            {
                return title;
            }
        }

        string metaTitle = GetMetaContent(html, "property", "og:title");
        if (String.IsNullOrWhiteSpace(metaTitle))
        {
            metaTitle = GetMetaContent(html, "name", "twitter:title");
        }
        if (String.IsNullOrWhiteSpace(metaTitle))
        {
            metaTitle = GetMetaContent(html, "name", "title");
        }
        if (!String.IsNullOrWhiteSpace(metaTitle))
        {
            return CleanExtractedTitle(metaTitle);
        }

        Match documentTitle = Regex.Match(
            html,
            "<title\\b[^>]*>(.*?)</title\\s*>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return documentTitle.Success
            ? CleanExtractedTitle(Regex.Replace(documentTitle.Groups[1].Value, "<[^>]+>", " "))
            : "";
    }

    private static string GetMetaContent(string html, string keyAttribute, string keyValue)
    {
        MatchCollection tags = Regex.Matches(html, "<meta\\b[^>]*>", RegexOptions.IgnoreCase);
        foreach (Match tag in tags)
        {
            if (String.Equals(
                    GetHtmlAttribute(tag.Value, keyAttribute),
                    keyValue,
                    StringComparison.OrdinalIgnoreCase))
            {
                return GetHtmlAttribute(tag.Value, "content");
            }
        }
        return "";
    }

    private static string GetHtmlAttribute(string tag, string attributeName)
    {
        Match attribute = Regex.Match(
            tag,
            @"(?:^|\s)" + Regex.Escape(attributeName) +
            @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))",
            RegexOptions.IgnoreCase);
        if (!attribute.Success)
        {
            return "";
        }
        for (int index = 1; index <= 3; index++)
        {
            if (attribute.Groups[index].Success)
            {
                return System.Net.WebUtility.HtmlDecode(attribute.Groups[index].Value);
            }
        }
        return "";
    }

    private static string DecodeJsonString(string value)
    {
        StringBuilder decoded = new StringBuilder(value.Length);
        for (int index = 0; index < value.Length; index++)
        {
            char current = value[index];
            if (current != '\\' || index + 1 >= value.Length)
            {
                decoded.Append(current);
                continue;
            }

            char escaped = value[++index];
            switch (escaped)
            {
                case '"': decoded.Append('"'); break;
                case '\\': decoded.Append('\\'); break;
                case '/': decoded.Append('/'); break;
                case 'b': decoded.Append('\b'); break;
                case 'f': decoded.Append('\f'); break;
                case 'n': decoded.Append('\n'); break;
                case 'r': decoded.Append('\r'); break;
                case 't': decoded.Append('\t'); break;
                case 'u':
                    if (index + 4 < value.Length)
                    {
                        int codePoint;
                        if (Int32.TryParse(
                            value.Substring(index + 1, 4),
                            System.Globalization.NumberStyles.HexNumber,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out codePoint))
                        {
                            decoded.Append((char)codePoint);
                            index += 4;
                        }
                        else
                        {
                            decoded.Append('\\').Append(escaped);
                        }
                    }
                    else
                    {
                        decoded.Append('\\').Append(escaped);
                    }
                    break;
                default:
                    decoded.Append('\\').Append(escaped);
                    break;
            }
        }
        return decoded.ToString();
    }

    private static string CleanExtractedTitle(string title)
    {
        string decoded = System.Net.WebUtility.HtmlDecode(title ?? "");
        decoded = decoded.Replace('\u00a0', ' ');
        decoded = Regex.Replace(decoded, @"\s+", " ").Trim();
        if (decoded.Length > 300)
        {
            decoded = decoded.Substring(0, 300).TrimEnd();
        }
        return decoded;
    }

    private static string AddCsvLine(string content, string[] fields)
    {
        if (content.Length > 0 && !content.EndsWith("\n", StringComparison.Ordinal))
        {
            content += Environment.NewLine;
        }
        for (int index = 0; index < fields.Length; index++)
        {
            if (index > 0)
            {
                content += ";";
            }
            content += "\"" + (fields[index] ?? "").Replace("\"", "\"\"") + "\"";
        }
        return content + Environment.NewLine;
    }

    private static List<string[]> ParseCsv(string content)
    {
        List<string[]> rows = new List<string[]>();
        List<string> row = new List<string>();
        StringBuilder field = new StringBuilder();
        bool inQuotes = false;
        for (int index = 0; index < content.Length; index++)
        {
            char current = content[index];
            if (inQuotes)
            {
                if (current == '"')
                {
                    if (index + 1 < content.Length && content[index + 1] == '"')
                    {
                        field.Append('"');
                        index++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(current);
                }
            }
            else if (current == '"')
            {
                if (field.Length != 0)
                {
                    throw new InvalidDataException("Le fichier candidatures.csv contient un champ mal forme.");
                }
                inQuotes = true;
            }
            else if (current == ';')
            {
                row.Add(field.ToString());
                field.Length = 0;
            }
            else if (current == '\r' || current == '\n')
            {
                row.Add(field.ToString());
                field.Length = 0;
                if (row.Count > 1 || row[0].Length > 0)
                {
                    rows.Add(row.ToArray());
                }
                row.Clear();
                if (current == '\r' && index + 1 < content.Length && content[index + 1] == '\n')
                {
                    index++;
                }
            }
            else
            {
                field.Append(current);
            }
        }
        if (inQuotes)
        {
            throw new InvalidDataException("Le fichier candidatures.csv contient un champ non termine.");
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row.ToArray());
        }
        return rows;
    }

    private static void WriteTextAtomically(string path, string content)
    {
        string temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, content, new UTF8Encoding(true));
            if (File.Exists(path))
            {
                File.Replace(temporaryPath, path, null);
            }
            else
            {
                File.Move(temporaryPath, path);
            }
        }
        catch (Exception writeException)
        {
            if (File.Exists(temporaryPath))
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception cleanupException)
                {
                    throw new IOException(
                        writeException.Message + " Le fichier temporaire n'a pas pu etre supprime : " +
                        cleanupException.Message,
                        writeException);
                }
            }
            throw;
        }
    }
    public sealed class SelectionForm : Form
    {
        private readonly ComboBox jobBoardComboBox;
        private readonly ComboBox companyComboBox;
        private readonly ComboBox localisationComboBox;
        private readonly TextBox jobTitleTextBox;
        private readonly TextBox folderNameTextBox;

        public string JobBoardName
        {
            get { return jobBoardComboBox.Text.Trim(); }
        }

        public string CompanyValue
        {
            get { return companyComboBox.Text.Trim(); }
        }

        public string Localisation
        {
            get { return localisationComboBox.Text.Trim(); }
        }

        public string JobTitle
        {
            get { return jobTitleTextBox.Text.Trim(); }
        }

        public string FolderName
        {
            get { return folderNameTextBox.Text.Trim(); }
        }

        public SelectionForm(
            Uri pageUri,
            List<string> knownJobBoards,
            string suggestedJobBoard,
            List<string> knownCompanies,
            string suggestedCompany,
            string suggestedJobTitle,
            string defaultFolderName)
        {
            Text = "Enregistrer une candidature";
            ClientSize = new Size(460, 380);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;

            Label pageLabel = new Label
            {
                AutoSize = false,
                Location = new Point(12, 12),
                Size = new Size(436, 20),
                Text = "Site d'emploi (adresse : " + pageUri.Host + ")"
            };
            Controls.Add(pageLabel);

            Label jobBoardLabel = new Label
            {
                AutoSize = true,
                Location = new Point(12, 38),
                Text = "Site d'emploi"
            };
            Controls.Add(jobBoardLabel);

            jobBoardComboBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                Location = new Point(12, 58),
                Size = new Size(436, 23),
                AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                AutoCompleteSource = AutoCompleteSource.ListItems,
                Text = suggestedJobBoard
            };
            foreach (string jobBoard in knownJobBoards)
            {
                jobBoardComboBox.Items.Add(jobBoard);
            }
            Controls.Add(jobBoardComboBox);

            Label companyLabel = new Label
            {
                AutoSize = true,
                Location = new Point(12, 91),
                Text = "Entreprise"
            };
            Controls.Add(companyLabel);

            companyComboBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                Location = new Point(12, 111),
                Size = new Size(436, 23),
                AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                AutoCompleteSource = AutoCompleteSource.ListItems,
                Text = suggestedCompany
            };
            foreach (string company in knownCompanies)
            {
                companyComboBox.Items.Add(company);
            }
            Controls.Add(companyComboBox);

            Label localisationLabel = new Label
            {
                AutoSize = true,
                Location = new Point(12, 144),
                Text = "Lieu du poste (ou de référence)"
            };
            Controls.Add(localisationLabel);

            localisationComboBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                Location = new Point(12, 164),
                Size = new Size(436, 23),
                AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                AutoCompleteSource = AutoCompleteSource.ListItems,
                Text = ""
            };
            // foreach (string localisation in new List<string>[])
            // {
            //     localisationComboBox.Items.Add(localisation);
            // }
            Controls.Add(localisationComboBox);

            Label jobTitleLabel = new Label
            {
                AutoSize = true,
                Location = new Point(12, 199),
                Text = "Intitulé du poste"
            };
            Controls.Add(jobTitleLabel);

            jobTitleTextBox = new TextBox
            {
                Location = new Point(12, 219),
                Size = new Size(436, 23),
                MaxLength = 300,
                Text = suggestedJobTitle ?? ""
            };
            Controls.Add(jobTitleTextBox);

            Label helpLabel = new Label
            {
                AutoSize = true,
                Location = new Point(12, 252),
                Text = "L'intitulé est extrait de la page ; vous pouvez le corriger."
            };
            Controls.Add(helpLabel);

            Label folderNameLabel = new Label
            {
                AutoSize = true,
                Location = new Point(12, 272),
                Text = "Nom du dossier"
            };
            Controls.Add(folderNameLabel);

            folderNameTextBox = new TextBox
            {
                Location = new Point(12, 292),
                Size = new Size(436, 23),
                MaxLength = 255,
                Text = defaultFolderName ?? ""
            };
            Controls.Add(folderNameTextBox);

            Button saveButton = new Button
            {
                Text = "Enregistrer",
                Location = new Point(258, 335),
                Size = new Size(92, 27)
            };
            saveButton.Click += delegate
            {
                string jobBoard = jobBoardComboBox.Text.Trim();
                string company = companyComboBox.Text.Trim();
                string jobTitle = jobTitleTextBox.Text.Trim();
                string folderName = folderNameTextBox.Text.Trim();
                string folderNameError = GetFolderNameValidationError(folderName);
                if (jobBoard.Length == 0)
                {
                    MessageBox.Show(
                        this,
                        "Saisissez ou selectionnez un jobBoard d'emploi.",
                        Text,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    jobBoardComboBox.Focus();
                    return;
                }
                if (company.Length == 0)
                {
                    MessageBox.Show(
                        this,
                        "Saisissez ou selectionnez une entreprise.",
                        Text,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    companyComboBox.Focus();
                    return;
                }
                if (jobTitle.Length == 0)
                {
                    MessageBox.Show(
                        this,
                        "Saisissez l'intitule du poste.",
                        Text,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    jobTitleTextBox.Focus();
                    return;
                }
                if (jobBoard.Length > 200)
                {
                    MessageBox.Show(
                        this,
                        "Le nom du jobBoard ne peut pas depasser 200 caracteres.",
                        Text,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    jobBoardComboBox.Focus();
                    return;
                }
                if (company.Length > 200)
                {
                    MessageBox.Show(
                        this,
                        "Le nom de l'entreprise ne peut pas depasser 200 caracteres.",
                        Text,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    companyComboBox.Focus();
                    return;
                }
                if (folderNameError != null)
                {
                    MessageBox.Show(
                        this,
                        folderNameError,
                        Text,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    folderNameTextBox.Focus();
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(saveButton);

            Button cancelButton = new Button
            {
                Text = "Annuler",
                Location = new Point(356, 335),
                Size = new Size(92, 27),
                DialogResult = DialogResult.Cancel
            };
            Controls.Add(cancelButton);

            AcceptButton = saveButton;
            CancelButton = cancelButton;
        }
    }

    private static ApplicationRecord FindExistingCandidature(
        List<ApplicationRecord> applications,
        string requestedUrl)
    {
        Uri requestedUri;
        if (!Uri.TryCreate(requestedUrl, UriKind.Absolute, out requestedUri))
        {
            return null;
        }

        foreach (ApplicationRecord application in applications)
        {
            Uri storedUri;
            if (application != null &&
                Uri.TryCreate(application.Url, UriKind.Absolute, out storedUri) &&
                Uri.Compare(
                    storedUri,
                    requestedUri,
                    UriComponents.AbsoluteUri,
                    UriFormat.UriEscaped,
                    StringComparison.Ordinal) == 0)
            {
                return application;
            }
        }

        return null;
    }

    private static string EnsureTrailingSeparator(string path)
    {
        string fullPath = Path.GetFullPath(path);
        if (!fullPath.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) &&
            !fullPath.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal))
        {
            fullPath += Path.DirectorySeparatorChar;
        }
        return fullPath;
    }

    private static string GetFolderNameValidationError(string folderName)
    {
        if (String.IsNullOrWhiteSpace(folderName))
        {
            return "Saisissez un nom pour le dossier.";
        }
        if (folderName.Length > 255)
        {
            return "Le nom du dossier ne peut pas depasser 255 caracteres.";
        }
        if (folderName == "." || folderName == ".." ||
            folderName[folderName.Length - 1] == '.' ||
            folderName[folderName.Length - 1] == ' ')
        {
            return "Le nom du dossier ne peut pas se terminer par un point ou un espace.";
        }
        foreach (char invalidCharacter in Path.GetInvalidFileNameChars())
        {
            if (folderName.IndexOf(invalidCharacter) >= 0)
            {
                return "Le nom du dossier contient un caractere interdit.";
            }
        }
        if (folderName.IndexOf(Path.DirectorySeparatorChar) >= 0 ||
            folderName.IndexOf(Path.AltDirectorySeparatorChar) >= 0)
        {
            return "Le nom doit désigner un dossier directement dans le dossier des candidatures.";
        }
        if (Regex.IsMatch(
            folderName,
            @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\..*)?$",
            RegexOptions.IgnoreCase))
        {
            return "Ce nom est réservé par Windows.";
        }
        return null;
    }

    private static void WriteJson<T>(string path, T value)
    {
        byte[] payload = Serialize(value);
        File.WriteAllBytes(path, payload);
    }

    private static void ReplaceLetterPlaceholders(
        string letterPath,
        NativeConfig config,
        string companyName,
        string localisation,
        string jobTitle)
    {
        if (config == null ||
            String.IsNullOrWhiteSpace(config.LibreOfficePython) ||
            !File.Exists(config.LibreOfficePython) ||
            String.IsNullOrWhiteSpace(config.LibreOfficeExecutable) ||
            !File.Exists(config.LibreOfficeExecutable) ||
            String.IsNullOrWhiteSpace(config.PlaceholderScript) ||
            !File.Exists(config.PlaceholderScript))
        {
            throw new FileNotFoundException(
                "LibreOffice et son script UNO sont requis pour personnaliser la lettre. " +
                "Relancez windows\\install.ps1 pour les configurer.");
        }

        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = config.LibreOfficePython,
            Arguments =
                QuoteCommandLineArgument(config.PlaceholderScript) + " " +
                QuoteCommandLineArgument(config.LibreOfficeExecutable) + " " +
                QuoteCommandLineArgument(letterPath) + " " +
                QuoteCommandLineArgument(companyName ?? "") + " " +
                QuoteCommandLineArgument(localisation ?? "") + " " +
                QuoteCommandLineArgument(jobTitle ?? ""),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        StringBuilder output = new StringBuilder();
        StringBuilder error = new StringBuilder();
        using (Process process = new Process())
        {
            process.StartInfo = startInfo;
            process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs args)
            {
                if (args.Data != null)
                {
                    output.AppendLine(args.Data);
                }
            };
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs args)
            {
                if (args.Data != null)
                {
                    error.AppendLine(args.Data);
                }
            };

            if (!process.Start())
            {
                throw new IOException("Impossible de lancer le traitement UNO de la lettre.");
            }
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            if (!process.WaitForExit(120000))
            {
                try
                {
                    process.Kill();
                }
                catch (Exception)
                {
                }
                throw new TimeoutException("LibreOffice a depasse le delai de personnalisation de la lettre.");
            }
            process.WaitForExit();

            if (process.ExitCode != 0)
            {
                string details = error.ToString().Trim();
                if (details.Length == 0)
                {
                    details = output.ToString().Trim();
                }
                throw new IOException(
                    "LibreOffice n'a pas pu personnaliser la lettre." +
                    (details.Length > 0 ? " " + details : ""));
            }
        }
    }

    private static string QuoteCommandLineArgument(string value)
    {
        StringBuilder quoted = new StringBuilder();
        quoted.Append('"');
        int backslashes = 0;
        foreach (char character in value)
        {
            if (character == '\\')
            {
                backslashes++;
            }
            else if (character == '"')
            {
                quoted.Append('\\', backslashes * 2 + 1);
                quoted.Append('"');
                backslashes = 0;
            }
            else
            {
                quoted.Append('\\', backslashes);
                backslashes = 0;
                quoted.Append(character);
            }
        }
        quoted.Append('\\', backslashes * 2);
        quoted.Append('"');
        return quoted.ToString();
    }

    private static byte[] ReadAll(Stream stream)
    {
        using (MemoryStream buffer = new MemoryStream())
        {
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
    }

    private static string GetSafeName(string name)
    {
        string safeName = name ?? "";
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            safeName = safeName.Replace(invalid, '_');
        }
        safeName = Regex.Replace(safeName, @"[\x00-\x1F<>:""/\\|?*]", "_");
        safeName = Regex.Replace(safeName, @"\s+", " ").Trim().TrimEnd('.', ' ');
        if (safeName.Length > 80)
        {
            safeName = safeName.Substring(0, 80).TrimEnd('.', ' ');
        }
        if (String.IsNullOrWhiteSpace(safeName))
        {
            safeName = "Candidature";
        }
        if (Regex.IsMatch(safeName, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\..*)?$", RegexOptions.IgnoreCase))
        {
            safeName = "_" + safeName;
        }
        return safeName;
    }
}
