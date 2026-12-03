using System.Runtime.Serialization;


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
