var target = Argument("target", "BuildTestAndPackage");

// Build variables
var sourceDirectory = Context.Environment.WorkingDirectory;

var sln = "benchmarkdotnetanalyser.sln";
var mainProj = "./src/BenchmarkDotNetAnalyser/BenchmarkDotNetAnalyser.csproj";
var unitTestsProj = "BenchmarkDotNetAnalyser.Tests.Unit.csproj";
var intTestsProj = "BenchmarkDotNetAnalyser.Tests.Integration.csproj";
var publishDir = "publish";
var unitTestDir = "test/BenchmarkDotNetAnalyser.Tests.Unit";
var integrationTestDir = "test/BenchmarkDotNetAnalyser.Tests.Integration";
var integrationTestResultsDir = "BenchmarkDotNetResults";
var sampleBenchmarksDir = "test/BenchmarkDotNetAnalyser.SampleBenchmarks/bin/Release/net10.0";
var sampleBenchmarksResults = "BenchmarkDotNet.Artifacts/results";
var sampleBenchmarksResultsDir = System.IO.Path.Combine(sampleBenchmarksDir, sampleBenchmarksResults);

var unitTestResultsOutputDir = System.IO.Path.Combine(unitTestDir, "TestResults");
var integrationTestResultsOutputDir = System.IO.Path.Combine(integrationTestDir, "TestResults");
var strykerOutputDir = System.IO.Path.Combine(unitTestDir, "StrykerOutput");

var strykerBreak = 69;
var strykerHigh = 80;
var strykerLow = 70;

// Mirrors Fake.BuildServer.GitHubActions.Environment
var isCi = bool.TryParse(EnvironmentVariable("CI"), out var ci) && ci;
var runNumber = isCi ? EnvironmentVariable("GITHUB_RUN_NUMBER") : "0";
var commitSha = EnvironmentVariable("GITHUB_SHA");
var gitRef = EnvironmentVariable("GITHUB_REF");
var versionSuffix = gitRef == null || gitRef == "refs/heads/main" ? "" : "-preview";

var version = $"0.5.{runNumber}{versionSuffix}";
var infoVersion = commitSha == null ? version : $"{version}.{commitSha}";

Information($"Ref: {gitRef ?? ""}");
Information($"Version: {version}");
Information($"Info Version: {infoVersion}");

DotNetMSBuildSettings AssemblyInfoParams(DotNetMSBuildSettings settings) =>
    settings
        .WithProperty("Version", version)
        .WithProperty("AssemblyInformationalVersion", infoVersion);

DotNetMSBuildSettings PackBuildParams(DotNetMSBuildSettings settings) =>
    settings.WithProperty("PackageVersion", version);

ProcessArgumentBuilder NoNodeReuse(ProcessArgumentBuilder args) => args.Append("/nodeReuse:False");

DotNetBuildSettings BuildOptions()
{
    var msBuildSettings = AssemblyInfoParams(new DotNetMSBuildSettings());
    msBuildSettings.WarningCodesAsError.Add("*");

    return new DotNetBuildSettings
    {
        Configuration = "Release",
        MSBuildSettings = msBuildSettings,
        ArgumentCustomization = NoNodeReuse,
    };
}

DotNetTestSettings TestOptions(string resultsDirectory) =>
    new DotNetTestSettings
    {
        NoBuild = false,
        Configuration = "Release",
        ResultsDirectory = resultsDirectory,
        ArgumentCustomization = args => args.Append("--coverage --coverage-output coverage.cobertura.xml --coverage-output-format cobertura --report-trx --report-trx-filename test_results.trx --report-html --report-gh --report-gh-step-summary-sections test-results --retry-failed-tests 3 --ignore-exit-code 8"),
    };

DotNetPackSettings PackOptions() =>
    new DotNetPackSettings
    {
        Configuration = "Release",
        MSBuildSettings = AssemblyInfoParams(PackBuildParams(new DotNetMSBuildSettings())),
        OutputDirectory = $"./{publishDir}/toolpackage",
        ArgumentCustomization = NoNodeReuse,
    };

// Equivalent of FAKE's DotNet.exec: runs `dotnet <args>` and reports success.
bool DotNetExec(string workingDirectory, string args)
{
    var exitCode = StartProcess("dotnet", new ProcessSettings
    {
        Arguments = args,
        WorkingDirectory = workingDirectory,
    });
    return exitCode == 0;
}

void DeleteDirectoryIfExists(string path)
{
    if (DirectoryExists(path))
    {
        DeleteDirectory(path, new DeleteDirectorySettings { Recursive = true, Force = true });
    }
}

void CopyFilesTo(FilePathCollection files, DirectoryPath targetPath)
{
    EnsureDirectoryExists(targetPath);
    CopyFiles(files, targetPath);
}

// Declare build targets
Task("Clean")
    .Does(() =>
{
    DeleteDirectoryIfExists(publishDir);
    CreateDirectory(publishDir);
    DeleteDirectoryIfExists(unitTestResultsOutputDir);
    DeleteDirectoryIfExists(integrationTestResultsOutputDir);
    DeleteDirectoryIfExists(strykerOutputDir);
});

Task("Restore")
    .IsDependentOn("Clean")
    .Does(() =>
{
    DotNetRestore(sln, new DotNetRestoreSettings { ArgumentCustomization = NoNodeReuse });
});

Task("Build")
    .IsDependentOn("Restore")
    .Does(() =>
{
    DotNetBuild(sln, BuildOptions());
});

Task("Unit Tests")
    .IsDependentOn("Build")
    .Does(() =>
{
    var proj = System.IO.Path.Combine(unitTestDir, unitTestsProj);
    DotNetTest(proj, TestOptions(unitTestResultsOutputDir));
});

Task("Integration Tests")
    .IsDependentOn("Unit Tests")
    .Does(() =>
{
    var proj = System.IO.Path.Combine(integrationTestDir, intTestsProj);
    DotNetTest(proj, TestOptions(integrationTestResultsOutputDir));
});

Task("Consolidate code coverage")
    .IsDependentOn("Integration Tests")
    .Does(() =>
{
    var args = $"reportgenerator -reports:\"./test/**/coverage.cobertura.xml\" -targetdir:\"./{publishDir}/codecoverage\" -reporttypes:\"HtmlSummary\"";

    if (!DotNetExec(sourceDirectory.FullPath, args)) throw new Exception("reportgenerator failed!");
});

Task("Package")
    .IsDependentOn("Consolidate code coverage")
    .Does(() =>
{
    DotNetPack(mainProj, PackOptions());
});

Task("BuildTestAndPackage")
    .IsDependentOn("Package")
    .Does(() =>
{
    Information("Done.");
});

Task("Run Sample benchmarks")
    .IsDependentOn("Build")
    .Does(() =>
{
    var args = "BenchmarkDotNetAnalyser.SampleBenchmarks.dll -f *";

    if (!DotNetExec(sampleBenchmarksDir, args)) throw new Exception("Sample benchmarks failed!");
});

Task("Copy benchmark results")
    .IsDependentOn("Run Sample benchmarks")
    .Does(() =>
{
    var sourcePath = sourceDirectory.Combine(sampleBenchmarksResultsDir);
    var targetPath = sourceDirectory.Combine(integrationTestDir).Combine(integrationTestResultsDir);

    Information(sourcePath.FullPath);
    Information(targetPath.FullPath);

    CopyFilesTo(GetFiles(sourcePath.FullPath + "/*.csv"), targetPath);
    CopyFilesTo(GetFiles(sourcePath.FullPath + "/*-report-full.json"), targetPath);
});

Task("Integration Tests Standalone")
    .IsDependentOn("Copy benchmark results")
    .Does(() =>
{
    var proj = System.IO.Path.Combine(integrationTestDir, intTestsProj);
    DotNetTest(proj, TestOptions(integrationTestResultsOutputDir));
});

Task("RebuildTestDataValidate")
    .IsDependentOn("Integration Tests Standalone")
    .Does(() =>
{
    Information("Done.");
});

Task("Stryker")
    .IsDependentOn("Build")
    .Does(() =>
{
    var args = $"dotnet-stryker --threshold-high {strykerHigh} --threshold-low {strykerLow} -b {strykerBreak}";

    if (!DotNetExec(unitTestDir, args)) throw new Exception("Stryker failed!");

    var strykerFiles = GetFiles(strykerOutputDir + "/**/mutation-report.html");
    var strykerTargetPath = System.IO.Path.Combine(publishDir, "stryker");

    CopyFilesTo(strykerFiles, strykerTargetPath);
    Information($"Stryker reports copied to {strykerTargetPath}.");
});

RunTarget(target);
