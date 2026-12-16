if(args.Length==0 || args.Contains("--help"))
{
    Console.WriteLine("Endless Apple playtest host\nUse --play with the documented session options. Standalone diagnostics live in tools/diagnostics/probe.");
    return 0;
}
if(!args.Contains("--play"))
{
    Console.Error.WriteLine("Expected --play. For standalone probes use tools/diagnostics/probe.");
    return 1;
}
try{return await PlaytestHost.RunAsync(args);}
catch(Exception e) when(e is IOException or ArgumentException or InvalidOperationException)
{
    var frame=new System.Diagnostics.StackTrace(e,true).GetFrame(0);
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new {status="invalid-play-configuration",failure=e.GetType().Name,source=frame?.GetMethod()?.DeclaringType?.Name,method=frame?.GetMethod()?.Name}));return 1;
}
