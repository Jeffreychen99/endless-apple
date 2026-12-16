#if DEBUG
using Endless.Apple.Protocol;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Endless.Apple.iOS;

internal sealed record WorldPipelineCapture(WorldPipelineReport Pipeline,WorldActionTiming[] Actions);
[JsonSerializable(typeof(WorldPipelineCapture))]
internal partial class WorldPipelineProfileJson:JsonSerializerContext {}

internal static class WorldPipelineProfile
{
    internal static void Save(WorldPipelineReport pipeline,IReadOnlyList<WorldActionTiming>? actions=null)
    {
        var capture=new WorldPipelineCapture(pipeline,actions?.ToArray()??[]);
        SaveFile("pipeline",JsonSerializer.Serialize(capture,WorldPipelineProfileJson.Default.WorldPipelineCapture));
    }
    private static void SaveFile(string prefix,string json)
    {
        try
        {
            var directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PipelineProfiles");
            Directory.CreateDirectory(directory);
            var path=Path.Combine(directory,$"{prefix}-{Guid.NewGuid():N}.json");
            File.WriteAllText(path,json);
            Console.WriteLine("WORLD_PIPELINE_PROFILE_PATH "+path);
        }
        catch(Exception error)when(error is IOException or UnauthorizedAccessException)
        {Console.WriteLine("World pipeline profile could not be saved.");}
    }
}
#endif
