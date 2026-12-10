using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.SymbolStore;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Globalization;
using System.Reflection;
using System.Linq;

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
public sealed class NativeResponse
{
    [DataMember(Name = "ok")]
    public bool Ok;

    [DataMember(Name = "missingPlaceholdersCount")]
    public int MissingPlaceholdersCount;

    [DataMember(Name = "folderName", EmitDefaultValue = false)]
    public string FolderName;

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
    [DataMember(Name = "langue des documents", Order = 7)]
    public string LangueDocuments;
}

[DataContract]
public sealed class ApplicationRecord
{
    [DataMember(Name = "dossier", Order = 0)]
    public string FolderName;
    [DataMember(Name = "date de telechargement", Order = 1)]
    public string DateDownloaded;
    [DataMember(Name = "url", Order = 2)]
    public string Url;
    [DataMember(Name = "site d'emploi", Order = 3)]
    public string SiteEmploi;
    [DataMember(Name = "entreprise", Order = 4)]
    public string Entreprise;
    [DataMember(Name = "lieu", Order = 5)]
    public string Lieu;
    [DataMember(Name = "intitule du poste", Order = 6)]
    public string IntitulePoste;
    [DataMember(Name = "langue des documents", Order = 7)]
    public string LangueDocuments;
}

public static class NativeHost
{
    private const int MaxMessageLength = 67108864;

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
            throw new FileNotFoundException("Configuration absente. Relancez l'installateur.");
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

        Uri pageUri;
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out pageUri) ||
            (pageUri.Scheme != Uri.UriSchemeHttp && pageUri.Scheme != Uri.UriSchemeHttps))
{
            throw new InvalidDataException("Firefox n'a pas fourni une URL HTTP ou HTTPS valide.");
        }

        if (String.IsNullOrWhiteSpace(config.LetterTemplatesDirectory) ||
            !Directory.Exists(config.LetterTemplatesDirectory))
        {
            throw new DirectoryNotFoundException("Le dossier des lettres configure est introuvable.");
        }

        Dictionary<string, List<string>> fichier_lettres =
            new Dictionary<string, List<string>>();
        foreach (string language in Directory.GetDirectories(config.LetterTemplatesDirectory))
        {
            string languageName = Path.GetFileName(language);
            List<string> templates = new List<string>();
            foreach (string template in Directory.GetFiles(language, "*.odt", SearchOption.TopDirectoryOnly))
            {
                templates.Add(Path.GetFileName(template));
            }
            templates = templates
                .OrderByDescending(template => File.GetLastWriteTime(Path.Combine(language, template)))
                .ThenBy(template => template, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (templates.Count > 0)
            {
                fichier_lettres.Add(languageName, templates);
            }
        }
        if (fichier_lettres.Count == 0)
        {
            throw new FileNotFoundException("Aucune lettre ODT n'est disponible dans le dossier configure.");
        }
        string normalizedUrl = pageUri.AbsoluteUri;
        string title = GetSafeName(request.Title);
        string folderName = null;
        string jobBoardName = null;
        string companyName = null;
        string localisation = null;
        string jobTitle = null;
        string selectedLanguage = null;
        string selectedCoverLetter = null;
        string folderPath = null;
        int missingPlaceholdersCount = 0;
        using (Mutex mutex = new Mutex(false, @"Local\GestionCandidatures.UrlIndex")) {
            bool ownsMutex = false;
            try {
                try { ownsMutex = mutex.WaitOne(); }
                catch (AbandonedMutexException) {
                    ownsMutex = true; }
                List<ApplicationRecord> knownApplications = ReadKnownApplications(config.ApplicationsDirectory);
                ApplicationRecord existingApplication = FindExistingCandidature(knownApplications, normalizedUrl);
                if (existingApplication != null) {
                    return new NativeResponse { Ok = true, Duplicate = true, FolderName = existingApplication.FolderName }; }
                DateTime downloadedAt = DateTime.Now;
                string timestamp = downloadedAt.ToString("yyyy-MM-dd_HH-mm-ss");
                string baseFolderName = timestamp + " - " + title;
                List<string> knownJobBoards = GetKnownJobBoards(knownApplications);
                Dictionary<string, List<string>> knownCompanies = GetKnownCompanies(knownApplications);
                using (SelectionForm form = new SelectionForm(
                    pageUri,
                    knownJobBoards,
                    GetSuggestedJobBoard(pageUri, knownApplications),
                    knownCompanies,
                    GetSuggestedCompany(request.Html, knownCompanies),
                    ExtractJobTitle(request.Html),
                    fichier_lettres,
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
                    selectedLanguage = form.SelectedLanguage;
                    selectedCoverLetter = form.SelectedCoverLetter;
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
                    if (String.IsNullOrWhiteSpace(selectedLanguage) ||
                        String.IsNullOrWhiteSpace(selectedCoverLetter))
                    {
                        throw new InvalidDataException("Selectionnez une langue et un modele de lettre.");
                    }
                    string sourceLetterPath = Path.Combine(
                        config.LetterTemplatesDirectory,
                        selectedLanguage,
                        selectedCoverLetter);
                    if (!File.Exists(sourceLetterPath))
                    {
                        throw new FileNotFoundException("Le modele de lettre selectionne est introuvable.");
                    }
                    string letterPath = Path.Combine(
                        folderPath,
                        Path.GetFileName(selectedCoverLetter));
                    File.WriteAllText(pagePath, request.Html, new UTF8Encoding(false));
                    File.Copy(sourceLetterPath, letterPath);
                    missingPlaceholdersCount = ReplaceLetterPlaceholders(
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
                            IntitulePoste = jobTitle,
                            LangueDocuments = selectedLanguage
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
            CandidatureMetadata metadata = new CandidatureMetadata
            {
                Url = normalizedUrl,
                SiteEmploi = jobBoardName,
                Entreprise = companyName,
                Lieu = localisation,
                IntitulePoste = jobTitle,
                LangueDocuments = selectedLanguage
            };
            string metadataPath = Path.Combine(folderPath, "candidature.json");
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
            MissingPlaceholdersCount = missingPlaceholdersCount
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
            List<FieldInfo> csvFields = GetCsvFields();
            if (rows.Count == 0 || rows[0].Length > csvFields.Count)
            {
                throw new InvalidDataException("L'en-tete du fichier candidatures.csv est invalide.");
            }
            for (int column = 0; column < rows[0].Length; column++)
            {
                if (!String.Equals(
                    rows[0][column],
                    GetCsvColumnName(csvFields[column]),
                    StringComparison.Ordinal))
                {
                    throw new InvalidDataException("L'en-tete du fichier candidatures.csv est invalide.");
                }
            }

            for (int index = 1; index < rows.Count; index++)
            {
                if (rows[index].Length != rows[0].Length)
                {
                    throw new InvalidDataException(
                        "La ligne " + (index + 1) + " du fichier candidatures.csv est invalide.");
                }
                ApplicationRecord application = new ApplicationRecord();
                for (int column = 0; column < rows[index].Length; column++)
                {
                    FieldInfo field = csvFields[column];
                    field.SetValue(application, ParseCsvValue(rows[index][column], field.FieldType));
                }
                applications.Add(application);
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

    private static Dictionary<string, List<string>> GetKnownCompanies(List<ApplicationRecord> applications)
    {
        Dictionary<string, List<string>> companies =
            new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (ApplicationRecord application in applications)
        {
            string company = (application.Entreprise ?? "").Trim();
            if (company.Length > 0)
            {
                if (!companies.ContainsKey(company))
                {
                    companies[company] = new List<string>();
                }
                string localisation = (application.Lieu ?? "").Trim();
                if (localisation.Length > 0 && !ContainsIgnoreCase(companies[company], localisation))
                {
                    companies[company].Add(localisation);
                }
            }
        }
        foreach (var kvp in companies)
        {
            kvp.Value.Sort(StringComparer.CurrentCultureIgnoreCase);
        }
        return companies;
    }

    private static List<string> GetKnownCompanyNames(Dictionary<string, List<string>> companies)
    {
        List<string> companyNames = new List<string>(companies.Keys);
        companyNames.Sort(StringComparer.CurrentCultureIgnoreCase);
        return companyNames;
    }

    private static string GetSuggestedJobBoard(Uri requestedUri, List<ApplicationRecord> applications)
    {
        string requestedHost = NormalizeHost(requestedUri.Host);
        List<string> matchingJobBoards = new List<string>();
        Uri storedUri;
        foreach (ApplicationRecord application in applications)
        {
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

    private static string GetSuggestedCompany(
        string htmlContent,
        Dictionary<string, List<string>> companies)
    {
        string suggestedCompany = null;
        int maxCount = 0;
        foreach (string company in GetKnownCompanyNames(companies))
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
        string[] words = companyName.Trim().Split(
            new char[] { ' ' },
            StringSplitOptions.RemoveEmptyEntries);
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
        List<FieldInfo> csvFields = GetCsvFields();
        StringBuilder content = new StringBuilder();
        string[] header = new string[csvFields.Count];
        for (int index = 0; index < csvFields.Count; index++)
        {
            header[index] = GetCsvColumnName(csvFields[index]);
        }
        AppendCsvLine(content, header);
        AppendCsvLine(content, GetCsvValues(newRecord, csvFields));
        foreach (ApplicationRecord application in existingApplications)
        {
            AppendCsvLine(content, GetCsvValues(application, csvFields));
        }
        WriteTextAtomically(csvPath, content.ToString());
    }

    private static List<FieldInfo> GetCsvFields()
    {
        List<FieldInfo> fields = new List<FieldInfo>(
            typeof(ApplicationRecord).GetFields(BindingFlags.Instance | BindingFlags.Public));
        fields.Sort(delegate(FieldInfo left, FieldInfo right)
        {
            DataMemberAttribute leftColumn = GetCsvColumn(left);
            DataMemberAttribute rightColumn = GetCsvColumn(right);
            if (leftColumn == null)
            {
                return rightColumn == null ? left.MetadataToken.CompareTo(right.MetadataToken) : 1;
            }
            if (rightColumn == null)
            {
                return -1;
            }
            return leftColumn.Order.CompareTo(rightColumn.Order);
        });
        return fields;
    }

    private static DataMemberAttribute GetCsvColumn(FieldInfo field)
    {
        return (DataMemberAttribute)Attribute.GetCustomAttribute(
            field,
            typeof(DataMemberAttribute));
    }

    private static string GetCsvColumnName(FieldInfo field)
    {
        DataMemberAttribute column = GetCsvColumn(field);
        return column == null || String.IsNullOrEmpty(column.Name) ? field.Name : column.Name;
    }

    private static string[] GetCsvValues(ApplicationRecord record, List<FieldInfo> fields)
    {
        string[] values = new string[fields.Count];
        for (int index = 0; index < fields.Count; index++)
        {
            values[index] = Convert.ToString(fields[index].GetValue(record), CultureInfo.InvariantCulture);
        }
        return values;
    }

    private static object ParseCsvValue(string value, Type fieldType)
    {
        if (fieldType == typeof(string))
        {
            return value;
        }
        Type nullableType = Nullable.GetUnderlyingType(fieldType);
        if (value.Length == 0 && (!fieldType.IsValueType || nullableType != null))
        {
            return null;
        }
        return Convert.ChangeType(value, nullableType ?? fieldType, CultureInfo.InvariantCulture);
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

    private static void AppendCsvLine(StringBuilder content, string[] fields)
    {
        for (int index = 0; index < fields.Length; index++)
        {
            if (index > 0)
            {
                content.Append(';');
            }
            content.Append('"');
            content.Append((fields[index] ?? "").Replace("\"", "\"\""));
            content.Append('"');
        }
        content.AppendLine();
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
        private readonly ListBox languageListBox;
        private readonly ListBox coverLetterListBox;
        private readonly ToolTip toolTip = new ToolTip();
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
        public string SelectedLanguage
        {
            get { return languageListBox.SelectedValue as string; }
        }
        public string SelectedCoverLetter
        {
            get { return coverLetterListBox.SelectedItem as string; }
        }
        public string FolderName
        {
            get { return folderNameTextBox.Text.Trim(); }
        }

        private T WithToolTip<T>(T control, string description) where T : Control
        {
            if (!string.IsNullOrEmpty(description))
            {
                toolTip.SetToolTip(control, description);
            }
            return control;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                toolTip.Dispose();
            }
            base.Dispose(disposing);
        }

        public SelectionForm(
            Uri pageUri,
            List<string> knownJobBoards,
            string suggestedJobBoard,
            Dictionary<string, List<string>> localisationsByCompany,
            string suggestedCompany,
            string suggestedJobTitle,
            Dictionary<string, List<string>> lettersByLanguage,
            string defaultFolderName)
        {
            Text = "Enregistrer une candidature";
            ClientSize = new Size(460, 520);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;

            toolTip.AutoPopDelay = 10000;
            toolTip.InitialDelay = 500;
            toolTip.ReshowDelay = 100;
            toolTip.ShowAlways = true;

            FlowLayoutPanel fieldsPanel = new FlowLayoutPanel
            {
                AutoScroll = true,
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                Padding = new Padding(12),
                WrapContents = false
            };
            Controls.Add(fieldsPanel);

            fieldsPanel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(430, 0), 
                Text = "Site d'emploi (adresse : " + pageUri.Host + ")" });

            fieldsPanel.Controls.Add(new Label { AutoSize = true, 
                Text = "Site d'emploi" });

            jobBoardComboBox = WithToolTip(new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                Size = new Size(430, 23),
                AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                AutoCompleteSource = AutoCompleteSource.ListItems,
                Text = suggestedJobBoard
            }, "Saisissez ou selectionnez le site sur lequel l'offre a ete publiee.");
            foreach (string jobBoard in knownJobBoards)
            {
                jobBoardComboBox.Items.Add(jobBoard);
            }
            fieldsPanel.Controls.Add(jobBoardComboBox);

            fieldsPanel.Controls.Add(new Label { AutoSize = true, 
                Text = "Entreprise" });

            companyComboBox = WithToolTip(new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                Size = new Size(430, 23),
                AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                AutoCompleteSource = AutoCompleteSource.ListItems,
                Text = suggestedCompany
            }, "Saisissez ou selectionnez le nom de l'entreprise.");
            companyComboBox.Items.AddRange(GetKnownCompanyNames(localisationsByCompany).ToArray());
            fieldsPanel.Controls.Add(companyComboBox);

            fieldsPanel.Controls.Add(new Label { AutoSize = true, 
                Text = "Lieu du poste" });

            localisationComboBox = WithToolTip(new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                Size = new Size(430, 23),
                AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                AutoCompleteSource = AutoCompleteSource.ListItems,
                Text = ""
            }, "Indiquez le lieu du poste ou le lieu de reference de l'offre.");
            fieldsPanel.Controls.Add(localisationComboBox);

            EventHandler updateLocalisations = delegate(object sender, EventArgs args)
            {
                localisationComboBox.Items.Clear();
                List<string> localisations;
                if (localisationsByCompany.TryGetValue(CompanyValue, out localisations))
                {
                    foreach (string localisation in localisations)
                    {
                        localisationComboBox.Items.Add(localisation);
                    }
                }
            };
            companyComboBox.TextChanged += updateLocalisations;
            updateLocalisations(companyComboBox, EventArgs.Empty);

            fieldsPanel.Controls.Add(new Label { AutoSize = true, 
                Text = "Intitulé du poste" });

            jobTitleTextBox = WithToolTip(new TextBox
            {
                Size = new Size(430, 23),
                MaxLength = 300,
                Text = suggestedJobTitle ?? ""
            }, "L'intitule est extrait de la page ; vous pouvez le corriger.");
            fieldsPanel.Controls.Add(jobTitleTextBox);

            fieldsPanel.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(430, 0), 
                Text = "L'intitulé est extrait de la page ; vous pouvez le corriger." });

            List<CultureInfo> languageRegions = new List<CultureInfo>();
            foreach (string language in lettersByLanguage.Keys)
            {
                languageRegions.Add(new CultureInfo(language));
            }

            fieldsPanel.Controls.Add(new Label { AutoSize = true, 
                Text = "Langue de la lettre",
                Visible = languageRegions.Count > 1});
            languageListBox = new ListBox
            {
                Size = new Size(430, 42),
                SelectionMode = SelectionMode.One,
                DataSource = languageRegions,
                DisplayMember = "DisplayName",
                ValueMember = "Name",
                Visible = languageRegions.Count > 1
            };
            fieldsPanel.Controls.Add(languageListBox);

            Label coverLetterLabel = new Label { AutoSize = true, 
                Text = "Modèle de lettre" };
            fieldsPanel.Controls.Add(coverLetterLabel);

            coverLetterListBox = new ListBox { Size = new Size(430, 42), SelectionMode = SelectionMode.One };
            fieldsPanel.Controls.Add(coverLetterListBox);

            fieldsPanel.Controls.Add(new Label { AutoSize = true, 
                Text = "Nom du dossier" });
            EventHandler updateCoverLetters = delegate(object sender, EventArgs args)
            {
                coverLetterListBox.Items.Clear();
                string selectedLanguage = SelectedLanguage;
                if (String.IsNullOrEmpty(selectedLanguage) ||
                    !lettersByLanguage.ContainsKey(selectedLanguage))
                {
                    coverLetterLabel.Visible = false;
                    coverLetterListBox.Visible = false;
                    return;
                }
                coverLetterListBox.Items.AddRange(lettersByLanguage[selectedLanguage].ToArray());
                if (coverLetterListBox.Items.Count > 0)
                {
                    coverLetterListBox.SelectedIndex = 0;
                }
                coverLetterLabel.Visible = coverLetterListBox.Items.Count > 1;
                coverLetterListBox.Visible = coverLetterListBox.Items.Count > 1;
            };
            languageListBox.SelectedIndexChanged += updateCoverLetters;
            updateCoverLetters(languageListBox, EventArgs.Empty);

            folderNameTextBox = WithToolTip(new TextBox
            {
                Size = new Size(430, 23),
                MaxLength = 255,
                Text = defaultFolderName ?? ""
            }, "Nom du dossier dans lequel la candidature sera enregistree.");
            fieldsPanel.Controls.Add(folderNameTextBox);

            Button saveButton = new Button
            { Text = "Enregistrer", Size = new Size(92, 27) };
            saveButton.Click += delegate
            {
                string folderNameError = GetFolderNameValidationError(FolderName);
                if (JobBoardName.Length == 0)
                {
                    MessageBox.Show(this,
                        "Saisissez ou selectionnez un jobBoard d'emploi.",
                        Text,MessageBoxButtons.OK,  MessageBoxIcon.Warning);
                    jobBoardComboBox.Focus();
                    return;
                }
                if (CompanyValue.Length == 0)
                {
                    MessageBox.Show(this,
                        "Saisissez ou selectionnez une entreprise.",
                        Text,MessageBoxButtons.OK,  MessageBoxIcon.Warning);
                    companyComboBox.Focus();
                    return;
                }
                if (JobTitle.Length == 0)
                {
                    MessageBox.Show(this,
                        "Saisissez l'intitule du poste.",
                        Text,MessageBoxButtons.OK,  MessageBoxIcon.Warning);
                    jobTitleTextBox.Focus();
                    return;
                }
                if (JobBoardName.Length > 200)
                {
                    MessageBox.Show(this,
                        "Le nom du jobBoard ne peut pas depasser 200 caracteres.",
                        Text,MessageBoxButtons.OK,  MessageBoxIcon.Warning);
                    jobBoardComboBox.Focus();
                    return;
                }
                if (CompanyValue.Length > 200)
                {
                    MessageBox.Show(this,
                        "Le nom de l'entreprise ne peut pas depasser 200 caracteres.",
                        Text,MessageBoxButtons.OK,  MessageBoxIcon.Warning);
                    companyComboBox.Focus();
                    return;
                }
                if (folderNameError != null)
                {
                    MessageBox.Show(this,
                        folderNameError,
                        Text,MessageBoxButtons.OK,  MessageBoxIcon.Warning);
                    folderNameTextBox.Focus();
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };

            Button cancelButton = new Button
            {
                Text = "Annuler",
                Size = new Size(92, 27),
                DialogResult = DialogResult.Cancel
            };

            FlowLayoutPanel buttonsPanel = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                Size = new Size(430, 40),
                WrapContents = false
            };
            buttonsPanel.Controls.Add(cancelButton);
            buttonsPanel.Controls.Add(saveButton);
            fieldsPanel.Controls.Add(buttonsPanel);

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

    private static int ReplaceLetterPlaceholders(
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
                "Relancez l'installateur pour les configurer.");
        }

        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = config.LibreOfficePython,
            Arguments =
                QuoteCommandLineArgument(config.PlaceholderScript) +
                " --executable=" + QuoteCommandLineArgument(config.LibreOfficeExecutable) +
                " --document=" + QuoteCommandLineArgument(letterPath) +
                " --company=" + QuoteCommandLineArgument(companyName ?? "") +
                " --location=" + QuoteCommandLineArgument(localisation ?? "") +
                " --title=" + QuoteCommandLineArgument(jobTitle ?? ""),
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

            int missingCount;
            if (!Int32.TryParse(
                output.ToString().Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out missingCount))
            {
                throw new InvalidDataException(
                    "Le script UNO n'a pas renvoye un nombre de champs placeholder absents valide.");
            }
            return missingCount;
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
