using System.Text.Json;
using System.Text.Json.Serialization;

namespace GramCooling;

/// <summary>
/// 他のアプリ（GramBoost など）で、ユーザーが冷却モード / 省エネ機能を選んだことを GramCooling に伝えるファイル。
/// %APPDATA%\GramCooling\request.json に置き、GramCooling が見つけたら「メニューで選んだ」のと同じく扱って消す
/// （その値を覚え、ブースト中ならその項目のブーストをやめる）。
/// </summary>
public sealed class UserRequest
{
    public const string FileName = "request.json";

    public LgCooling.Mode? Cooling { get; set; }
    public bool? Saver { get; set; }

    public static string Dir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GramCooling");

    private static string FilePath => Path.Combine(Dir, FileName);

    private static readonly JsonSerializerOptions JsonOptions = new() { Converters = { new JsonStringEnumConverter() } };

    public void Write()
    {
        Directory.CreateDirectory(Dir);
        // 書きかけを読まれないよう、別名で書いてから置き換える
        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(tmp, FilePath, overwrite: true);
    }

    /// <summary>リクエストがあれば読んで消す。無ければ null。</summary>
    public static UserRequest? Take()
    {
        try
        {
            if (!File.Exists(FilePath))
                return null;
            var request = JsonSerializer.Deserialize<UserRequest>(File.ReadAllText(FilePath), JsonOptions);
            File.Delete(FilePath);
            return request;
        }
        catch (IOException)
        {
            return null;  // 書き込み中。次の通知で読む
        }
        catch (JsonException)
        {
            try { File.Delete(FilePath); } catch { }
            return null;
        }
    }
}
