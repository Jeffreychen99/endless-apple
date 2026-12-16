var benchmark=TestRunOptions.BenchmarkMode(args);
if(benchmark=="--frame-pipeline-benchmark"){FramePipelineBenchmarks.Run(args);return;}
if(benchmark=="--terrain-viewport-benchmark"){TerrainViewportBenchmarks.Run(args);return;}
if(benchmark=="--map-dictionary-benchmark"){MapDictionaryBenchmarks.Run(args);return;}
if(benchmark=="--speech-render-benchmark"){SpeechRenderBenchmarks.Run(args);return;}
if(benchmark=="--map-render-benchmark")
{
    MapRenderBenchmarks.Run(args.SkipWhile(a=>a!="--assets").Skip(1).FirstOrDefault()
        ??throw new ArgumentException("Map rendering benchmark requires --assets."));return;
}

await TestSuiteRunner.RunAsync(args);
