using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarlightCode.Services;

public sealed class LocalStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string RootDirectory { get; }

    public LocalStore()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        RootDirectory = Path.Combine(local, "StarlightCode");
        Directory.CreateDirectory(RootDirectory);
    }

    public T Load<T>(string fileName, T defaultValue) where T : new()
    {
        string path = Path.Combine(RootDirectory, fileName);
        if (!File.Exists(path))
        {
            return defaultValue;
        }

        try
        {
            string json = File.ReadAllText(path);
            T? value = JsonSerializer.Deserialize<T>(json, JsonOptions);
            return value is null ? defaultValue : value;
        }
        catch (JsonException)
        {
            return defaultValue;
        }
        catch (IOException)
        {
            return defaultValue;
        }
    }

    public void Save<T>(string fileName, T value)
    {
        string path = Path.Combine(RootDirectory, fileName);
        string temp = path + ".tmp";
        string json = JsonSerializer.Serialize(value, JsonOptions);
        File.WriteAllText(temp, json);
        if (File.Exists(path))
        {
            File.Copy(path, path + ".bak", true);
        }
        File.Move(temp, path, true);
    }

    public string ResolveWorkingDirectory()
    {
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string path = Path.Combine(documents, "StarlightCodeWorkspace");
        Directory.CreateDirectory(path);
        return path;
    }
}
