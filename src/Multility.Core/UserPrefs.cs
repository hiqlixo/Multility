using System.Text.Json;

namespace Multility.Core;

/// <summary>Preferências locais (favoritos e recentes), salvas em JSON na pasta do usuário.</summary>
public sealed class UserPrefs
{
    public const int MaxRecents = 8;

    public List<string> Favorites { get; set; } = ["convert-image", "convert-media", "clinical-units"];

    public List<string> Recents { get; set; } = [];

    /// <summary>Modo do quadro da janela no Windows 11 (0 = padrão). Trocado com Ctrl+Shift+F.</summary>
    public int FrameMode { get; set; }

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Multility", "prefs.json");

    public bool IsFavorite(string toolId) => Favorites.Contains(toolId);

    /// <returns>true se passou a ser favorito.</returns>
    public bool ToggleFavorite(string toolId)
    {
        if (Favorites.Remove(toolId)) return false;
        Favorites.Add(toolId);
        return true;
    }

    public void Touch(string toolId)
    {
        Recents.Remove(toolId);
        Recents.Insert(0, toolId);
        if (Recents.Count > MaxRecents) Recents.RemoveRange(MaxRecents, Recents.Count - MaxRecents);
    }

    public static UserPrefs Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var prefs = JsonSerializer.Deserialize<UserPrefs>(File.ReadAllText(path));
                if (prefs is not null)
                {
                    prefs.Favorites ??= [];
                    prefs.Recents ??= [];
                    return prefs;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Arquivo corrompido ou inacessível: volta ao padrão.
        }
        return new UserPrefs();
    }

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Preferências são conveniência; falhar ao salvar não deve derrubar o app.
        }
    }
}
