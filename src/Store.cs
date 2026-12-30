using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace KleinPet;

internal static class Store
{
    internal static void Write<T>(string path,T data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(data, new JsonSerializerOptions {WriteIndented=true}),new UTF8Encoding(false));
            File.Move(tmp,path,true);
        }
        finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }

    internal static AiSettings ReadAi(string localFile)
    {
        try
        {
            var path=Program.ExistingData("ai-settings.json");
            if(!File.Exists(path))return new();
            var ai=JsonSerializer.Deserialize<AiSettings>(File.ReadAllText(path))??new();
            if(!path.Equals(localFile,StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(ai.SystemPrompt) || ai.SystemPrompt.StartsWith("你是克喵，戴小礼帽的黑色猫猫虫", StringComparison.Ordinal))
                ai.SystemPrompt=KleinVoice.Prompt;
            if(ai.ApiKey?.StartsWith("dpapi:",StringComparison.Ordinal)==true)
            {
                try { ai.ApiKey=Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ai.ApiKey.Substring(6)),null,DataProtectionScope.CurrentUser)); }
                catch(Exception ex) when (ex is CryptographicException or FormatException) { ai.ApiKey=""; }
            }
            return ai;
        }
        catch(Exception e) when(e is IOException or JsonException or UnauthorizedAccessException) {return new();}
    }
    internal static void WriteAi(string path,AiSettings ai)
    {
        string key=string.IsNullOrWhiteSpace(ai.ApiKey)?"":"dpapi:"+Convert.ToBase64String(
            ProtectedData.Protect(Encoding.UTF8.GetBytes(ai.ApiKey),null,DataProtectionScope.CurrentUser));
        Write(path,new {ai.Mode,ai.LocalEndpoint,ai.LocalModel,ai.ApiEndpoint,ai.ApiModel,ApiKey=key,ai.SystemPrompt});
    }
}