internal static class TestSuiteRunnerTests
{
    public static int Run()
    {
        var checks=0;var called=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        void Reject(Action action){try{action();}catch(ArgumentException){checks++;return;}throw new Exception("Invalid validation selection was accepted.");}
        var registry=new TestSuiteRegistry();
        registry.Add("shared",()=>Task.FromResult(++called));registry.Add("other",()=>Task.FromResult(++called));
        registry.Group("one","shared");registry.Group("both","shared","other");
        var plan=registry.Plan(["one","both","ONE"]);
        Check(plan.Select(s=>s.Name).SequenceEqual(["shared","other"]) && called==0,"overlapping selections plan each executable suite once without executing it");
        Reject(()=>registry.Plan(["one","missing"]));
        Check(called==0,"unknown selections fail before running any valid earlier suite");
        registry.Group("cycle","cycle");
        try{registry.Plan(["cycle"]);throw new Exception("Cycle accepted.");}catch(InvalidOperationException){checks++;}
        var options=TestRunOptions.Parse(["--quest-dialogue-only","--history-only","--suite","one,both","--plan"]);
        Check(options.PlanOnly && options.Selections.SequenceEqual(["quest-dialogue","history","one","both"]),"several legacy and named selectors compose rather than first-match wins");
        Reject(()=>TestRunOptions.Parse(["--suite"]));Reject(()=>TestRunOptions.Parse(["--suite",", ,"]));
        Reject(()=>TestRunOptions.Parse(["--assets",""]));Reject(()=>TestRunOptions.Parse(["--profile","missing"]));
        Reject(()=>TestRunOptions.Parse(["--unknown"]));Reject(()=>TestRunOptions.Parse(["--profile","feature"]));
        Check(TestRunOptions.Parse([]).Selections.SequenceEqual(["default"]),"no-argument default remains broad");
        registry.Add("assets",()=>Task.FromResult(++called),requiresAssets:true);
        Reject(()=>TestSuiteRunner.ValidateAssets(registry.Plan(["one","assets"]),null));
        Check(called==0,"missing assets cannot allow a partially executed validation run");
        var real=TestSuites.Create(new TestRunOptions());
        var quests=real.Plan(["quest-dialogue","history"]);
        Check(quests.Count(s=>s.Name=="QuestTests.Run")==1 && quests.Count==3,"real dialogue/history overlap keeps one common model suite and both session suites");
        Check(real.Plan(["full"]).Any(s=>s.Name=="CoreAssetTests.Assets") && real.Plan(["full"]).Any(s=>s.Name=="ObjectInteractionTests.RunAsync"),"full plan includes asset-dependent checks absent from old default");
        Reject(()=>TestSuiteRunner.ValidateAssets(real.Plan(["locker-render"]),null));
        Check(real.Plan(["full"]).Count==real.ExecutableCount,"full profile contains every registered executable suite exactly once");
        Check(TestRunOptions.Parse(["--profile","p0"]).Selections.SequenceEqual(["p0"]) && real.Plan(["p0"]).Any(s=>s.Name=="SessionTaskSelectionTests.Run"),"P0 profile includes scheduling regression coverage");
        Check(TestRunOptions.Parse(["--profile","p1"]).Selections.SequenceEqual(["p1"]) && real.Plan(["p1"]).Any(s=>s.Name=="MapDownloadTests.RunAsync"),"P1 profile includes map transfers and skill flows");
        Reject(()=>TestRunOptions.BenchmarkMode(["--frame-pipeline-benchmark","--quest-dialogue-only"]));
        Reject(()=>TestRunOptions.BenchmarkMode(["--frame-pipeline-benchmark","--map-render-benchmark"]));
        Check(TestRunOptions.BenchmarkMode(["--map-dictionary-benchmark","--benchmark-output","fixture.json"])=="--map-dictionary-benchmark","benchmark mode retains its own supported options");
        return checks+ManualTimeProviderTests.Run();
    }
}
