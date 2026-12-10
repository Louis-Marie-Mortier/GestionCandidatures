using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;


[DataContract]
public sealed class NativeConfig
{
    [DataMember(Name = "applicationsDirectory")]
    public string ApplicationsDirectory;

    [DataMember(Name = "letterTemplatesDirectory")]
    public string LetterTemplatesDirectory;

    [DataMember(Name = "libreOfficePython")]
    public string LibreOfficePython;

    [DataMember(Name = "libreOfficeExecutable")]
    public string LibreOfficeExecutable;

    [DataMember(Name = "placeholderScript")]
    public string PlaceholderScript;
}
public static class NativeConfigLoader
{
    public static NativeConfig LoadNativeConfig()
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

        return config;
    }

    public static NativeConfig LoadNativeConfigForUserInfo()
    {
        NativeConfig config = LoadNativeConfig();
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
}
