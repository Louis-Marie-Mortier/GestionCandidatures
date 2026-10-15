using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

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

}

[DataContract]
public sealed class NativeResponse
{
    [DataMember(Name = "ok")]
    public bool Ok;

    [DataMember(Name = "folderName", EmitDefaultValue = false)]
    public string FolderName;

    [DataMember(Name = "error", EmitDefaultValue = false)]
    public string Error;

    [DataMember(Name = "duplicate")]
    public bool Duplicate;
}

[DataContract]
public sealed class CandidatureMetadata
{
    [DataMember(Name = "url")]
    public string Url;
}

public static class NativeHost
{
    private const int MaxMessageLength = 67108864;

    public static int Main()
    {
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

                string existingFolder = FindExistingCandidature(config.ApplicationsDirectory, normalizedUrl);
                if (existingFolder != null)
                {
                    return new NativeResponse
                    {
                        Ok = true,
                        Duplicate = true,
                        FolderName = Path.GetFileName(existingFolder)
                    };
                }

                string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
                string baseFolderName = timestamp + " - " + title;
                string folderName = baseFolderName;
                string folderPath = Path.Combine(config.ApplicationsDirectory, folderName);
                int suffix = 2;
                while (Directory.Exists(folderPath) || File.Exists(folderPath))
                {
                    folderName = baseFolderName + " (" + suffix + ")";
                    folderPath = Path.Combine(config.ApplicationsDirectory, folderName);
                    suffix++;
                }

                Directory.CreateDirectory(folderPath);
                string pagePath = Path.Combine(folderPath, title + ".html");
                string letterPath = Path.Combine(folderPath, Path.GetFileName(config.LetterTemplate));
                File.WriteAllText(pagePath, request.Html, new UTF8Encoding(false));
                File.Copy(config.LetterTemplate, letterPath);

                FileAttributes attributes = File.GetAttributes(letterPath);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(letterPath, attributes & ~FileAttributes.ReadOnly);
                }

                WriteJson(
                    Path.Combine(folderPath, "candidature.json"),
                    new CandidatureMetadata { Url = normalizedUrl });

                return new NativeResponse { Ok = true, FolderName = folderName };
            }
            finally
            {
                if (ownsMutex)
                {
                    mutex.ReleaseMutex();
                }
            }
        }
    }

    private static string FindExistingCandidature(string applicationsDirectory, string requestedUrl)
    {
        if (!Directory.Exists(applicationsDirectory))
        {
            return null;
        }

        foreach (string folder in Directory.GetDirectories(applicationsDirectory))
        {
            string metadataPath = Path.Combine(folder, "candidature.json");
            if (!File.Exists(metadataPath))
            {
                continue;
            }

            CandidatureMetadata metadata;
            using (FileStream stream = File.OpenRead(metadataPath))
            {
                metadata = Deserialize<CandidatureMetadata>(ReadAll(stream));
            }

            Uri storedUri;
            if (metadata != null &&
                Uri.TryCreate(metadata.Url, UriKind.Absolute, out storedUri) &&
                Uri.Compare(
                    storedUri,
                    new Uri(requestedUrl),
                    UriComponents.AbsoluteUri,
                    UriFormat.UriEscaped,
                    StringComparison.Ordinal) == 0)
            {
                return folder;
            }
        }

        return null;
    }

    private static void WriteJson<T>(string path, T value)
    {
        byte[] payload = Serialize(value);
        File.WriteAllBytes(path, payload);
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
