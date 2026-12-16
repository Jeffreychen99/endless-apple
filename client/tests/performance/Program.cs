using System.Diagnostics;
using System.Text.Json;
using Endless.Apple.World;

try
{
    var options=new Dictionary<string,string>(StringComparer.Ordinal);
    for(var i=0;i<args.Length;i++)
    {
        if(args[i]=="--help")
        {Console.WriteLine("Offline CPU profiling: --assets PATH [--scenario all|idle|walking|crowded|effects] [--samples 120] [--warmup 30] [--width 390] [--height 700] [--map 15] [--scale 1] [--desktop 0|1] [--output PATH]");return;}
        if(args[i] is not ("--assets" or "--scenario" or "--samples" or "--warmup" or "--width" or "--height" or "--output" or "--map" or "--scale" or "--desktop")
            || i+1==args.Length || args[i+1].StartsWith("--",StringComparison.Ordinal) || !options.TryAdd(args[i],args[++i]))
            throw new ArgumentException("Unknown, duplicate or incomplete profiling option.");
    }
    var root=options.GetValueOrDefault("--assets")??throw new ArgumentException("--assets is required; only local original assets are used.");
    int Number(string name,int fallback,int min,int max)
    {
        if(!options.TryGetValue(name,out var value))return fallback;
        if(!int.TryParse(value,out var result) || result<min || result>max)throw new ArgumentException($"{name} must be between {min} and {max}.");
        return result;
    }
    var samples=Number("--samples",120,10,10000);var warmup=Number("--warmup",30,1,1000);
    var width=Number("--width",390,1,2048);var height=Number("--height",700,1,1536);
    var mapId=Number("--map",15,1,64008);
    var desktop=Number("--desktop",0,0,1)==1;
    var scale=options.TryGetValue("--scale",out var scaleText)?double.Parse(scaleText,System.Globalization.CultureInfo.InvariantCulture):1;
    if(!double.IsFinite(scale) || scale<.25 || scale>2.5)throw new ArgumentException("Scale must be between .25 and 2.5.");
    var selected=options.GetValueOrDefault("--scenario","all");
    var kinds=Enum.GetValues<WorldFrameScenarioKind>().Where(k=>selected=="all" || string.Equals(k.ToString(),selected,StringComparison.OrdinalIgnoreCase)).ToArray();
    if(kinds.Length==0)throw new ArgumentException("Unknown scenario; choose all, idle, walking, crowded or effects.");
    WorldFrameInput Capture(WorldFrameScenario scenario,WorldFrameInput template,double seconds)
    {
        var now=100000+(long)(seconds*1000);
        return scenario.Capture(template,seconds,now) with {PresentationMilliseconds=now};
    }
    var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,$"data/maps/{mapId:D5}.emf")));
    var reports=new List<object>();
    foreach(var kind in kinds)
    {
        var art=new WorldArtwork(root){DesktopLifeEffects=desktop};var scenario=new WorldFrameScenario(kind,art);
        var renderer=new WorldFrameRenderer(root,art);var picking=new WorldPicking();var pool=new FrameBufferPool();
        var template=new WorldFrameInput(map,1,0,width,height,scale,[],[],[],new HashSet<(int,int)>(),null,[],[],[],1,false,null,null,null,true,0);
        using var buffer=pool.Rent(width,height);
        // Verify that enabling instrumentation preserves exact pixels and picking.
        if(kind==WorldFrameScenarioKind.Idle)
        {
            var input=Capture(scenario,template,0);
            var baseline=new WorldFrameRenderer(root,new(root){DesktopLifeEffects=desktop}).Render(input,buffer.Raster,picking,0);
            var pixels=(byte[])buffer.Raster.Rgba.Clone();var expected=picking.ActorAt(width/2,height/2);
            var measured=renderer.Render(input,buffer.Raster,picking,0,true);
            if(baseline.Timings is not null || measured.Timings is null || !pixels.AsSpan().SequenceEqual(buffer.Raster.Rgba)
                || expected!=picking.ActorAt(width/2,height/2))throw new Exception("Instrumentation changed reference output.");
        }
        for(var i=0;i<warmup;i++)renderer.Render(Capture(scenario,template,i/30.0),buffer.Raster,picking,i/30.0,true);
        var timings=new List<WorldFrameOutput>(samples);var captureTimes=new List<double>(samples);long captureBytes=0;
        for(var i=0;i<samples;i++)
        {
            var seconds=(i+warmup)/30.0;var started=Stopwatch.GetTimestamp();var before=GC.GetAllocatedBytesForCurrentThread();
            var input=Capture(scenario,template,seconds);
            captureBytes+=GC.GetAllocatedBytesForCurrentThread()-before;captureTimes.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            timings.Add(renderer.Render(input,buffer.Raster,picking,seconds,true));
        }
        object Distribution(IEnumerable<double> values)
        {var ordered=values.Order().ToArray();return new {medianMs=ordered[(ordered.Length-1)/2],p95Ms=ordered[(int)Math.Ceiling(ordered.Length*.95)-1]};}
        var report=new {scenario=kind.ToString(),samples,warmup,width,height,mapId,scale,desktop,render=Distribution(timings.Select(t=>t.RenderMilliseconds)),
            capture=Distribution(captureTimes),captureBytesPerFrame=captureBytes/samples,renderBytesPerFrame=timings.Sum(t=>t.AllocatedBytes)/samples,
            stages=new {frameSetup=Distribution(timings.Select(t=>t.Timings!.Value.FrameSetupMilliseconds)),
                sceneSetup=Distribution(timings.Select(t=>t.Timings!.Value.SceneSetupMilliseconds)),terrain=Distribution(timings.Select(t=>t.Timings!.Value.TerrainMilliseconds)),
                scenePreparation=Distribution(timings.Select(t=>t.Timings!.Value.ScenePreparationMilliseconds)),world=Distribution(timings.Select(t=>t.Timings!.Value.WorldMilliseconds)),
                feedback=Distribution(timings.Select(t=>t.Timings!.Value.FeedbackMilliseconds)),lighting=Distribution(timings.Select(t=>t.Timings!.Value.LightingMilliseconds))}};
        reports.Add(report);
        Console.WriteLine($"{kind}: render median {timings.Select(t=>t.RenderMilliseconds).Order().ElementAt((samples-1)/2):F2}ms; {report.renderBytesPerFrame:N0} render bytes/frame");
    }
    var cadenceMap=map;var cadence=new WorldFrameCadence(_=>0);cadence.SetMapInterval(cadenceMap,int.MaxValue);
    var stationary=new WorldFrameInput(cadenceMap,1,0,width,height,scale,[],[],[],new HashSet<(int,int)>(),null,[],[],[],null,false,null,null,null,true,0);
    cadence.ShouldRender(stationary,0);cadence.ShouldRender(stationary,1000);
    var idleFrames=0;for(var tick=1001;tick<=2000;tick++)if(cadence.ShouldRender(stationary,tick))idleFrames++;
    var json=JsonSerializer.Serialize(new {schema=1,counters=new {idleFramesFor1000UnchangedTicks=idleFrames},environment="development host CPU; instrumented synthetic workloads; not phone FPS, native presentation or energy",reports},new JsonSerializerOptions{WriteIndented=true});
    if(options.TryGetValue("--output",out var output))
    {Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);File.WriteAllText(output,json);}
    else Console.WriteLine(json);
}
catch(Exception error)
{Console.Error.WriteLine(error.Message);Environment.ExitCode=1;}
