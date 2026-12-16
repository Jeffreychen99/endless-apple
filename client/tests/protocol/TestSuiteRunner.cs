using System.Diagnostics;
using System.Text.Json;

internal sealed record TestSuite(string Name,Func<Task<int>>? Run,string[] Dependencies,bool RequiresAssets=false);

internal sealed class TestSuiteRegistry
{
    private readonly Dictionary<string,TestSuite> suites=new(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<string> Names=>suites.Keys;
    public int ExecutableCount=>suites.Values.Count(s=>s.Run is not null);
    public void Add(string name,Func<Task<int>> run,bool requiresAssets=false)
        =>suites.Add(name,new(name,run,[],requiresAssets));
    public void Group(string name,params string[] dependencies)=>suites.Add(name,new(name,null,dependencies));
    public IReadOnlyList<TestSuite> Plan(IEnumerable<string> selections)
    {
        var complete=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visiting=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result=new List<TestSuite>();
        void Visit(string name)
        {
            if(complete.Contains(name))return;
            if(!suites.TryGetValue(name,out var suite))throw new ArgumentException($"Unknown test suite: {name}. Use --list-suites.");
            if(!visiting.Add(name))throw new InvalidOperationException($"Cyclic test suite dependency: {name}.");
            foreach(var dependency in suite.Dependencies)Visit(dependency);
            visiting.Remove(name);complete.Add(name);
            if(suite.Run is not null)result.Add(suite);
        }
        foreach(var selection in selections)Visit(selection);
        return result;
    }
}

internal sealed class TestRunOptions
{
    public string? Assets,Previews,SpeechFile,TimingOutput;
    public bool PlanOnly,List;
    public List<string> Selections {get;}=[];
    public static string? BenchmarkMode(string[] args)
    {
        string[] modes=["--frame-pipeline-benchmark","--terrain-viewport-benchmark","--map-dictionary-benchmark","--speech-render-benchmark","--map-render-benchmark"];
        var selected=args.Where(modes.Contains).ToArray();
        if(selected.Length==0)return null;
        if(selected.Length!=1)throw new ArgumentException("Choose one benchmark per invocation.");
        var mode=selected[0];
        string[] values=mode switch
        {
            "--terrain-viewport-benchmark"=>["--assets","--baseline","--write-baseline"],
            "--map-render-benchmark"=>["--assets"],
            "--map-dictionary-benchmark"=>["--benchmark-output"],
            _=>["--assets","--benchmark-output"]
        };
        for(var i=0;i<args.Length;i++)
        {
            if(args[i]==mode)continue;
            if(!values.Contains(args[i]))throw new ArgumentException("Benchmark options cannot be combined with test selections or unknown flags: "+args[i]);
            if(++i>=args.Length || string.IsNullOrWhiteSpace(args[i]) || args[i].StartsWith("--",StringComparison.Ordinal))
                throw new ArgumentException("Benchmark option requires a value.");
        }
        return mode;
    }
    public static TestRunOptions Parse(string[] args)
    {
        var result=new TestRunOptions();var explicitProfile=false;var assetsOnly=false;
        for(var i=0;i<args.Length;i++)
        {
            var arg=args[i];
            string Value()
            {
                if(i+1>=args.Length || string.IsNullOrWhiteSpace(args[i+1]) || args[i+1].StartsWith("--",StringComparison.Ordinal))throw new ArgumentException($"{arg} requires a value.");
                return args[++i];
            }
            switch(arg)
            {
                case "--suite":
                    var names=Value().Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
                    if(names.Length==0)throw new ArgumentException("--suite requires at least one suite name.");
                    result.Selections.AddRange(names);break;
                case "--profile":
                    var profile=Value();
                    if(profile is not ("quick" or "feature" or "default" or "full" or "p0" or "p1"))throw new ArgumentException($"Unknown validation profile: {profile}.");
                    explicitProfile=true;if(profile!="feature")result.Selections.Add(profile);break;
                case "--all-suites":result.Selections.Add("full");explicitProfile=true;break;
                case "--assets":result.Assets=Path.GetFullPath(Value());assetsOnly=true;break;
                case "--previews":result.Previews=Value();break;
                case "--speech-preview-file":result.SpeechFile=Value();break;
                case "--timing-output":result.TimingOutput=Value();break;
                case "--plan":result.PlanOnly=true;break;
                case "--list-suites":result.List=true;break;
                case "--quest-assets":case "--weapon-assets":case "--picking-assets":
                    result.Assets=Path.GetFullPath(Value());result.Selections.Add("default");result.Selections.Add("core-"+arg[2..]);break;
                default:
                    if(arg.StartsWith("--",StringComparison.Ordinal) && arg.EndsWith("-only",StringComparison.Ordinal))result.Selections.Add(arg[2..^5]);
                    else throw new ArgumentException($"Unknown validation argument: {arg}.");
                    break;
            }
        }
        if(explicitProfile && result.Selections.Count==0)throw new ArgumentException("The feature profile requires --suite NAME.");
        if(result.Selections.Count==0 && !result.List)
        {
            result.Selections.Add("default");
            if(assetsOnly)result.Selections.Add("core-assets");
        }
        return result;
    }
}

internal static class TestSuiteRunner
{
    internal static void ValidateAssets(IReadOnlyList<TestSuite> plan,string? assets)
    {
        var required=plan.Where(s=>s.RequiresAssets).Select(s=>s.Name).ToArray();
        if(required.Length>0 && (assets is null || !Directory.Exists(assets)))
            throw new ArgumentException("Selected suites require --assets PATH before any tests run: "+string.Join(", ",required));
    }
    public static async Task RunAsync(string[] args)
    {
        var options=TestRunOptions.Parse(args);var registry=TestSuites.Create(options);
        if(options.List){Console.WriteLine(string.Join("\n",registry.Names.Order(StringComparer.Ordinal)));return;}
        var plan=registry.Plan(options.Selections);
        var skipped=registry.Plan(["full"]).Count-plan.Count;
        Console.WriteLine($"Plan: {plan.Count} unique suites selected; {skipped} unselected. {string.Join(", ",plan.Select(s=>s.Name))}");
        if(options.PlanOnly)return;
        ValidateAssets(plan,options.Assets);
        var results=new List<TestSuiteResult>();var total=Stopwatch.StartNew();
        try
        {
            foreach(var suite in plan)
            {
                ScenarioTiming.BeginSuite();
                var watch=Stopwatch.StartNew();
                try
                {
                    var checks=await suite.Run!();
                    results.Add(new(suite.Name,true,checks,watch.Elapsed.TotalMilliseconds,null,ScenarioTiming.Snapshot()));
                    Console.WriteLine($"PASS {suite.Name}: {checks} checks, {watch.Elapsed.TotalSeconds:F3}s");
                }
                catch(Exception error)
                {
                    results.Add(new(suite.Name,false,0,watch.Elapsed.TotalMilliseconds,error.Message,ScenarioTiming.Snapshot()));
                    Console.Error.WriteLine($"FAIL {suite.Name} after {watch.Elapsed.TotalSeconds:F3}s: {error}");
                    throw;
                }
            }
        }
        finally
        {
            var report=new {selectedSuites=plan.Count,completedSuites=results.Count,passedSuites=results.Count(r=>r.Passed),
                failedSuites=results.Count(r=>!r.Passed),checks=results.Sum(r=>r.Checks),elapsedMilliseconds=total.Elapsed.TotalMilliseconds,
                skippedSuites=skipped,unrunSuites=plan.Skip(results.Count).Select(s=>s.Name).ToArray(),suites=results};
            if(options.TimingOutput is {} path)
            {
                var full=Path.GetFullPath(path);Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
            }
            Console.WriteLine($"{(report.failedSuites==0 && report.unrunSuites.Length==0?"PASS":"FAIL")}: {report.completedSuites}/{report.selectedSuites} suites, {report.checks} checks, {total.Elapsed.TotalSeconds:F3}s. Checks include cheap pixel/parameter comparisons; they are not scenario counts.");
        }
    }
}
internal sealed record TestSuiteResult(string Name,bool Passed,int Checks,double ElapsedMilliseconds,string? Failure,ScenarioCost[] Scenarios);
