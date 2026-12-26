// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Security;
using System.Text.Json.Nodes;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Microsoft.DotNet.Build.Tasks;

namespace Microsoft.CoreSdkTasks.Tests;

// In-process MSBuild changes process-wide state that other layout tests use.
[TestClass]
[DoNotParallelize]
public class SdkJsonLayoutTests : SdkTest
{
    private const string Targets = "_ValidateLegacyWindowsSdk;_PublishRoslynFiles;PublishDotnetFormat;PublishTestCli;GenerateCliRuntimeConfigurationFiles;" +
        "MakeFscRunnableAndMoveToPublishDir;RemoveFscFilesAfterPublish;PublishNetSdks;PublishDotnetWatchToRedist;RetargetTools;RemoveResourcesFromDotnetDeps";

    private const string RuntimeConfig = """
        {
          "runtimeOptions": {
            "frameworks": [
              { "name": "Microsoft.NETCore.App", "version": "1.0.0" },
              { "name": "Microsoft.AspNetCore.App", "version": "2.0.0" },
              { "name": "Microsoft.WindowsDesktop.App", "version": "3.0.0" }
            ],
            "rollForward": "Major",
            "configProperties": { "Custom.Property": "preserved" }
          },
          "custom": "preserved"
        }
        """;

    private const string Deps = """
        {
          "runtimeTarget": { "name": "test/test-rid" },
          "targets": {
            "test": {
              "redist/1.0.0": {
                "runtime": { "redist.dll": {}, "tool_msbuild.dll": {}, "tool_nuget.dll": {}, "tool_cli.dll": {} },
                "resources": { "en/redist.resources.dll": { "locale": "en" } }
              },
              "Dependency/2.0.0": {
                "runtime": { "Helper.dll": { "custom": "preserved" } },
                "runtimeTargets": {
                  "runtimes/any/native/extension.targets": { "assetType": "native", "rid": "any" },
                  "runtimes/any/native/extension.props": { "assetType": "native", "rid": "any" },
                  "runtimes/test/native/keep.so": { "assetType": "native", "rid": "test" }
                },
                "resources": { "en/Helper.resources.dll": { "locale": "en" } }
              }
            }
          },
          "libraries": {
            "redist/1.0.0": { "type": "project", "custom": "preserved" },
            "Dependency/2.0.0": { "type": "package", "sha512": "preserved" }
          },
          "custom": "preserved"
        }
        """;

    /// <summary>
    /// Verifies synthetic runtime assets and relocated imports are removed while dependency
    /// libraries and unrelated fields survive, and only dotnet loses resource sections.
    /// </summary>
    [TestMethod]
    public void FinalizationPreservesDependenciesAndToolSpecificResources()
    {
        JsonProject project = CreateProject();
        project.Build();

        foreach (string path in new[]
        {
            project.Output("Roslyn", "bincore", "csc.runtimeconfig.json"),
            project.Output("DotnetTools", "dotnet-format", "BuildHost-netcore", "BuildHost.runtimeconfig.json"),
            project.Output("vstest.console.runtimeconfig.json")
        })
        {
            JsonNode config = ReadJson(path);
            JsonNode? frameworks = config["runtimeOptions"]?["frameworks"];
            Assert.IsNotNull(frameworks);
            var versions = new Dictionary<string, string>();
            foreach (JsonNode? framework in frameworks.AsArray())
            {
                Assert.IsNotNull(framework);
                string? name = framework["name"]?.GetValue<string>();
                string? version = framework["version"]?.GetValue<string>();
                Assert.IsNotNull(name);
                Assert.IsNotNull(version);
                versions.Add(name, version);
            }
            versions.Should().BeEquivalentTo(new Dictionary<string, string>
            {
                ["Microsoft.NETCore.App"] = "9.0.0",
                ["Microsoft.AspNetCore.App"] = "8.0.0",
                ["Microsoft.WindowsDesktop.App"] = "3.0.0"
            });
            config["runtimeOptions"]?["rollForward"]?.GetValue<string>().Should().Be("Major");
            config["runtimeOptions"]?["configProperties"]?["Custom.Property"]?.GetValue<string>().Should().Be("preserved");
            config["custom"]?.GetValue<string>().Should().Be("preserved");
        }
        File.ReadAllBytes(project.Output("testhost-latest.runtimeconfig.json"))
            .Should().Equal(File.ReadAllBytes(project.TestHostInput));

        foreach (string tool in new[] { "MSBuild", "dotnet", "NuGet.CommandLine.XPlat" })
        {
            JsonNode deps = ReadJson(project.Output(tool + ".deps.json"));
            JsonNode? libraries = deps["libraries"];
            Assert.IsNotNull(libraries);
            libraries.AsObject().Select(pair => pair.Key).Should().Equal("Dependency/2.0.0", tool + ".deps.json/1.0.0");
            deps["custom"]?.GetValue<string>().Should().Be("preserved");
            JsonNode? targets = deps["targets"];
            Assert.IsNotNull(targets);
            foreach (JsonNode? target in targets.AsObject().Select(pair => pair.Value))
            {
                Assert.IsNotNull(target);
                JsonNode? runtime = target[tool + ".deps.json/1.0.0"]?["runtime"];
                Assert.IsNotNull(runtime);
                runtime.AsObject().Should().BeEmpty();
                target["Dependency/2.0.0"]?["runtime"]?["Helper.dll"]?["custom"]?.GetValue<string>().Should().Be("preserved");
                JsonNode? runtimeTargets = target["Dependency/2.0.0"]?["runtimeTargets"];
                Assert.IsNotNull(runtimeTargets);
                runtimeTargets.AsObject().Select(pair => pair.Key)
                    .Should().Equal("runtimes/test/native/keep.so");
                foreach (JsonNode? library in target.AsObject().Select(pair => pair.Value))
                {
                    Assert.IsNotNull(library);
                    (library["resources"] is not null).Should().Be(tool != "dotnet");
                }
            }
        }
        File.ReadAllText(project.Output("extension.targets")).Should().Be("targets");
        File.ReadAllText(project.Output("extension.props")).Should().Be("props");
        foreach (string name in new[] { "tool_msbuild", "tool_nuget", "tool_cli", "redist" })
        {
            File.Exists(project.Output(name + ".dll")).Should().BeFalse();
            File.Exists(project.Output(name + ".pdb")).Should().BeFalse();
        }
    }

    /// <summary>
    /// Verifies deps edits and reverts produce the same JSON
    /// as clean finalization and stabilize on subsequent unchanged invocations.
    /// </summary>
    [TestMethod]
    public void DepsEditsAndRevertsMatchCleanFinalization()
    {
        JsonProject project = CreateProject();
        project.Build();
        Dictionary<string, byte[]> original = Contents(project.JsonFiles);
        project.EditDepsInput(changed: true);
        project.Build();
        project.JsonFiles.Any(path => !File.ReadAllBytes(path).SequenceEqual(original[path])).Should().BeTrue();

        JsonProject clean = CreateProject();
        clean.EditDepsInput(changed: true);
        clean.Build();
        foreach (string path in project.JsonFiles)
        {
            File.ReadAllBytes(path).Should().Equal(File.ReadAllBytes(clean.Output(Path.GetRelativePath(project.OutputDirectory, path))));
        }
        Dictionary<string, DateTime> changed = Snapshot(project.JsonFiles);
        project.Build();
        AssertTimestamps(changed);

        project.EditDepsInput(changed: false);
        project.Build();
        AssertContents(original);
    }

    /// <summary>
    /// Verifies each deleted finalized or package-copied JSON output is repaired without
    /// rewriting its settled siblings or depending on installer-wide directory deletion.
    /// </summary>
    [TestMethod]
    public void DeletedOutputsAreRepairedWithoutRewritingSiblings()
    {
        JsonProject project = CreateProject();
        project.Build();
        foreach (string missing in project.JsonFiles.Where(path => path != project.Output("redist.deps.json") &&
            path != project.Output("redist.runtimeconfig.json")))
        {
            byte[] expected = File.ReadAllBytes(missing);
            Dictionary<string, DateTime> siblings = Snapshot(project.JsonFiles.Where(path => path != missing));
            File.Delete(missing);
            project.Build();
            File.ReadAllBytes(missing).Should().Equal(expected);
            AssertTimestamps(siblings);
        }
    }

    /// <summary>
    /// Verifies F# retains unmodified synthetic publish inputs outside the SDK, removes
    /// stale shipping tool_fsc files, and leaves unrelated F# payload files intact.
    /// </summary>
    [TestMethod]
    public void FSharpRetainsRawInputsWithoutShippingSyntheticFiles()
    {
        JsonProject project = CreateProject();
        string oldPackage = Path.Combine("library-packs", "FSharp.Core.1.0.0.nupkg");
        string newPackage = Path.Combine("library-packs", "FSharp.Core.2.0.0.nupkg");
        Write(project.FSharpInput(oldPackage), "old package");
        project.Build();
        File.ReadAllText(project.Output("FSharp", oldPackage)).Should().Be("old package");
        byte[] raw = File.ReadAllBytes(project.FSharpInput("tool_fsc.deps.json"));
        File.ReadAllBytes(project.FSharpPublished("tool_fsc.deps.json")).Should().Equal(raw);
        File.ReadAllText(project.FSharpPublished("tool_fsc.deps.json")).Should().Contain("tool_fsc.dll");
        File.ReadAllText(project.Output("FSharp", "fsc.deps.json")).Should().NotContain("tool_fsc.dll");
        File.ReadAllBytes(project.Output("FSharp", "fsc.deps.json")).Should().Equal(File.ReadAllBytes(project.Output("FSharp", "fsi.deps.json")));
        File.ReadAllBytes(project.Output("FSharp", "fsc.runtimeconfig.json")).Should().Equal(File.ReadAllBytes(project.Output("FSharp", "fsi.runtimeconfig.json")));
        Dictionary<string, DateTime> finalized = Snapshot(project.JsonFiles);
        foreach (string suffix in new[] { ".dll", ".pdb", ".deps.json", ".runtimeconfig.json" })
        {
            Write(project.Output("FSharp", "tool_fsc" + suffix), "stale");
        }
        string unowned = Write(project.Output("FSharp", "unowned.txt"), "preserved");
        File.Delete(project.FSharpInput(oldPackage));
        // Model the child Publish's cleanup of files removed from its inputs.
        File.Delete(project.FSharpPublished(oldPackage));
        Write(project.FSharpInput(newPackage), "new package");
        project.Build();
        File.Exists(project.Output("FSharp", oldPackage)).Should().BeFalse();
        File.ReadAllText(project.Output("FSharp", newPackage)).Should().Be("new package");
        AssertTimestamps(finalized);
        foreach (string suffix in new[] { ".dll", ".pdb", ".deps.json", ".runtimeconfig.json" })
        {
            File.Exists(project.Output("FSharp", "tool_fsc" + suffix)).Should().BeFalse();
        }
        File.ReadAllText(unowned).Should().Be("preserved");
        File.ReadAllText(project.Output("FSharp", "payload.dll")).Should().Be("payload");
    }

    [TestMethod]
    [DataRow("", "stock")]
    [DataRow("win_nt4", "selected")]
    [DataRow("win_nt5", "selected")]
    [DataRow("win_95", "selected")]
    public void LegacyProfilePublishesTheSelectedRoslynToolset(string profile, string expected)
    {
        JsonProject project = CreateProject();
        string selected = Path.Combine(project.Root, "selected-roslyn");
        Write(Path.Combine(selected, "bincore", "csc.dll"), "selected");
        Write(Path.Combine(selected, "bincore", "csc.runtimeconfig.json"), RuntimeConfig);
        Write(Path.Combine(project.Root, "packages", "microsoft.net.compilers.toolset", "1.0.0", "tasks", "netcore", "bincore", "csc.dll"), "stock");
        project.Build(new()
        {
            ["LegacyWindowsHost"] = profile,
            ["LegacyWindowsRoslynToolsetPath"] = selected
        });
        File.ReadAllText(project.Output("Roslyn", "bincore", "csc.dll")).Should().Be(expected);
    }

    [TestMethod]
    [DataRow(false, "")]
    [DataRow(true, "win_nt5")]
    [DataRow(true, "win_nt4")]
    [DataRow(true, "win_95")]
    public void LegacyProfileIsOptInAndFinalizesAllToolConfigsWithoutWarmRewrites(bool enabled, string profile)
    {
        JsonProject project = CreateProject();
        var properties = new Dictionary<string, string>();
        if (enabled)
        {
            properties["LegacyWindowsHost"] = profile;
        }
        var options = new Dictionary<string, bool>
        {
            ["System.Runtime.UseLegacyWindowsCompatibility"] = true,
            ["System.Globalization.PredefinedCulturesOnly"] = false,
            ["Microsoft.Build.EnableLegacyWindows"] = true
        };
        if (profile == "win_95")
        {
            options.Add("System.Diagnostics.Process.UseToolhelpSnapshot", true);
            options.Add("System.Threading.ThreadPool.UseWindowsThreadPool", false);
        }
        var inputs = project.EvaluateProfile(properties);
        if (enabled)
        {
            inputs.Aot.Should().Be("false");
            inputs.Options.Should().BeEquivalentTo(options.ToDictionary(pair => pair.Key, pair => pair.Value.ToString().ToLowerInvariant()));
        }
        else
        {
            inputs.Aot.Should().BeEmpty();
            inputs.Options.Should().BeEmpty();
        }
        byte[] rawFSharp = File.ReadAllBytes(project.FSharpInput("tool_fsc.runtimeconfig.json"));
        byte[] rawPackage = File.ReadAllBytes(project.PackageRuntimeConfigInput);
        project.Build(properties);
        string[] configs = project.JsonFiles.Where(path => path.EndsWith(".runtimeconfig.json", StringComparison.Ordinal)
            && !Path.GetFileName(path).StartsWith("testhost-", StringComparison.Ordinal)).ToArray();
        configs.Should().HaveCount(14);
        foreach (string path in configs)
        {
            JsonNode config = ReadJson(path);
            foreach ((string key, bool value) in options)
            {
                JsonNode? actual = config["runtimeOptions"]?["configProperties"]?[key];
                if (enabled)
                {
                    Assert.IsNotNull(actual, path + "/" + key);
                    actual.GetValue<bool>().Should().Be(value);
                }
                else
                {
                    actual.Should().BeNull(path + "/" + key);
                }
            }
            config["runtimeOptions"]?["configProperties"]?["Custom.Property"]?.GetValue<string>().Should().Be("preserved");
        }
        File.ReadAllBytes(project.Output("testhost-latest.runtimeconfig.json"))
            .Should().Equal(File.ReadAllBytes(project.TestHostInput));
        Dictionary<string, DateTime> timestamps = Snapshot(project.JsonFiles);
        project.Build(properties);
        AssertTimestamps(timestamps);
        File.ReadAllBytes(project.FSharpInput("tool_fsc.runtimeconfig.json")).Should().Equal(rawFSharp);
        File.ReadAllBytes(project.PackageRuntimeConfigInput).Should().Equal(rawPackage);
        if (enabled)
        {
            Dictionary<string, byte[]> configured = Contents(configs);
            // Model the SDK generator replacing redist's source after profile inputs change.
            project.PrepareOutput(project.OutputDirectory);
            project.Build();
            foreach (string path in configs)
            {
                foreach (string key in options.Keys)
                {
                    ReadJson(path)["runtimeOptions"]?["configProperties"]?[key].Should().BeNull(path + "/" + key);
                }
            }
            project.Build(properties);
            AssertContents(configured);
        }
    }

    [TestMethod]
    [DataRow("win_98", "windows", "x86", "false")]
    [DataRow("win_95", "windows", "x64", "false")]
    [DataRow("win_nt6", "windows", "x86", "false")]
    [DataRow("win_nt5", "windows", "x64", "false")]
    [DataRow("win_nt5", "linux", "x86", "false")]
    [DataRow("win_nt5", "windows", "x86", "true")]
    public void LegacyProfileRejectsUnqualifiedSdkConfigurations(string profile, string os, string architecture, string aot)
    {
        JsonProject project = CreateProject();
        project.Build(new Dictionary<string, string>
        {
            ["LegacyWindowsHost"] = profile,
            ["TargetOS"] = os,
            ["TargetArchitecture"] = architecture,
            ["_ShouldPublishDotnetAot"] = aot
        }, success: false);
        File.Exists(project.Output("dotnet.runtimeconfig.json")).Should().BeFalse();
    }

    private JsonProject CreateProject() =>
        new(TestAssetsManager.CreateTestDirectory(identifier: Guid.NewGuid().ToString("N")).Path);

    private static JsonNode ReadJson(string path)
    {
        JsonNode? node = JsonNode.Parse(File.ReadAllText(path));
        Assert.IsNotNull(node);
        return node;
    }

    private static Dictionary<string, byte[]> Contents(IEnumerable<string> paths) =>
        paths.ToDictionary(path => path, File.ReadAllBytes);

    private static Dictionary<string, DateTime> Snapshot(IEnumerable<string> paths) =>
        paths.ToDictionary(path => path, File.GetLastWriteTimeUtc);

    private static void AssertContents(Dictionary<string, byte[]> contents)
    {
        foreach ((string path, byte[] bytes) in contents)
        {
            File.ReadAllBytes(path).Should().Equal(bytes, "{0} is unchanged", path);
        }
    }

    private static void AssertTimestamps(Dictionary<string, DateTime> timestamps)
    {
        foreach ((string path, DateTime timestamp) in timestamps)
        {
            File.GetLastWriteTimeUtc(path).Should().Be(timestamp, "{0} is unchanged", path);
        }
    }

    private static string Write(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)
            ?? throw new ArgumentException("The file must have a parent directory.", nameof(path)));
        File.WriteAllText(path, contents);
        return path;
    }

    private static string Escape(string value) =>
        SecurityElement.Escape(value) ?? throw new ArgumentNullException(nameof(value));

    private sealed class JsonProject
    {
        private readonly string _project;
        private readonly string _originalDeps;

        public JsonProject(string root)
        {
            Root = root;
            PrepareOutput(OutputDirectory);
            _originalDeps = File.ReadAllText(Output("redist.deps.json"));
            string packages = Path.Combine(root, "packages");
            string roslyn = Path.Combine(packages, "microsoft.net.compilers.toolset", "1.0.0", "tasks", "netcore", "bincore");
            string testCli = Path.Combine(packages, "microsoft.testplatform.cli", "1.0.0", "contentFiles", "any", "net10.0");
            PackageRuntimeConfigInput = Write(Path.Combine(packages, "nuget.build.tasks.console", "1.0.0",
                "contentFiles", "any", "net10.0", "NuGet.Build.Tasks.Console.runtimeconfig.json"), RuntimeConfig);
            string format = Path.Combine(root, "bin", "dotnet-format", "Debug", "test-framework");
            Write(Path.Combine(roslyn, "csc.runtimeconfig.json"), RuntimeConfig);
            Write(Path.Combine(testCli, "vstest.console.dll"), "synthetic");
            Write(Path.Combine(testCli, "vstest.console.runtimeconfig.json"), RuntimeConfig);
            Write(Path.Combine(format, "BuildHost-netcore", "BuildHost.runtimeconfig.json"), RuntimeConfig);
            TestHostInput = Write(Path.Combine(testCli, "testhost-latest.runtimeconfig.json"), RuntimeConfig);
            Write(Path.Combine(root, "bin", "dotnet-watch", "Debug", "test-framework", "dotnet-watch.runtimeconfig.json"), RuntimeConfig);
            foreach (string sdk in new[] { "Razor", "StaticWebAssets", "BlazorWebAssembly", "WebAssembly" })
            {
                string sdkRoot = Path.Combine(root, "bin", "Debug", "Sdks", "Microsoft.NET.Sdk." + sdk);
                Write(Path.Combine(sdkRoot, "Sdk", "Sdk.props"), "<Project />");
                if (sdk != "WebAssembly")
                {
                    Write(Path.Combine(sdkRoot, "tools", sdk + ".runtimeconfig.json"), RuntimeConfig);
                }
            }
            Write(FSharpInput("tool_fsc.dll"), "synthetic");
            Write(FSharpInput("tool_fsc.pdb"), "symbols");
            Write(FSharpInput("payload.dll"), "payload");
            Write(FSharpInput("tool_fsc.runtimeconfig.json"), RuntimeConfig);
            Write(FSharpInput("tool_fsc.deps.json"), Deps.Replace("redist", "tool_fsc"));

            string assembly = typeof(UpdateRuntimeConfig).Assembly.Location;
            string builtIn = Path.Combine(Path.GetDirectoryName(typeof(Project).Assembly.Location)
                ?? throw new InvalidOperationException("The MSBuild assembly must have a parent directory."), "Microsoft.Build.Tasks.Core.dll");
            string usingTasks = string.Join(Environment.NewLine,
                new[] { "ChangeEntryPointLibraryName", "RemoveAssetFromDepsPackages", "UpdateRuntimeConfig" }
                    .Select(name => $"<UsingTask TaskName=\"{name}\" AssemblyFile=\"{Escape(assembly)}\" />")
                    .Concat(new[] { "Copy", "Delete", "Move", "RemoveDir", "MSBuild", "ReadLinesFromFile", "WriteLinesToFile", "FindUnderPath" }
                        .Select(name => $"<UsingTask TaskName=\"Microsoft.Build.Tasks.{name}\" AssemblyFile=\"{Escape(builtIn)}\" />")));
            string source = LayoutFiles.GetPath("GenerateLayout.targets",
                Path.Combine("src", "Layout", "redist", "targets", "GenerateLayout.targets"));
            File.Copy(source, Path.Combine(root, "GenerateLayout.targets"));
            File.Copy(LayoutFiles.GetPath("LegacyWindows.props", Path.Combine("src", "Layout", "LegacyWindows.props")),
                Path.Combine(root, "LegacyWindows.props"));
            _project = Write(Path.Combine(root, "json-layout.proj"), $$"""
                <Project>
                  {{usingTasks}}
                  <PropertyGroup>
                    <OutputPath>{{Escape(OutputDirectory + Path.DirectorySeparatorChar)}}</OutputPath>
                    <IntermediateOutputPath>{{Escape(Path.Combine(root, "obj") + Path.DirectorySeparatorChar)}}</IntermediateOutputPath>
                    <ArtifactsBinDir>{{Escape(Path.Combine(root, "bin") + Path.DirectorySeparatorChar)}}</ArtifactsBinDir>
                    <NuGetPackageRoot>{{Escape(packages + Path.DirectorySeparatorChar)}}</NuGetPackageRoot>
                    <Configuration>Debug</Configuration>
                    <NetCurrent>test-framework</NetCurrent>
                    <TargetName>redist</TargetName>
                    <RepoRoot>{{Escape(root + Path.DirectorySeparatorChar)}}</RepoRoot>
                    <SdkTargetFramework>test-framework</SdkTargetFramework>
                    <Version>test-version</Version>
                    <OSName>win</OSName>
                    <TargetOS>windows</TargetOS>
                    <TargetArchitecture>x86</TargetArchitecture>
                    <MicrosoftNetCompilersToolsetVersion>1.0.0</MicrosoftNetCompilersToolsetVersion>
                    <MicrosoftTestPlatformCLIPackageVersion>1.0.0</MicrosoftTestPlatformCLIPackageVersion>
                    <MicrosoftNETCoreAppRuntimePackageVersion>9.0.0</MicrosoftNETCoreAppRuntimePackageVersion>
                    <MicrosoftAspNetCoreAppRuntimePackageVersion>8.0.0</MicrosoftAspNetCoreAppRuntimePackageVersion>
                  </PropertyGroup>
                  <ItemGroup>
                    <None Include="{{Escape(PackageRuntimeConfigInput)}}" NuGetPackageId="NuGet.Build.Tasks.Console"
                          TargetPath="NuGet.Build.Tasks.Console.runtimeconfig.json" CopyToOutputDirectory="PreserveNewest" />
                  </ItemGroup>
                  <Import Project="LegacyWindows.props" />
                  <Import Project="GenerateLayout.targets" />
                  <!-- Model already-built SDK/tool inputs; exercise the real copy/finalization targets. -->
                  <Target Name="PublishNETAnalyzers" />
                  <Target Name="PublishBlazorWasmTools" />
                  <Target Name="PublishStaticWebAssetsTools" />
                  <Target Name="PublishRazorSdkTools" />
                </Project>
                """);
            Write(Path.Combine(root, "tools", "tool_fsc.csproj"), $$"""
                <Project>
                  <UsingTask TaskName="Microsoft.Build.Tasks.Copy" AssemblyFile="{{Escape(builtIn)}}" />
                  <Target Name="Publish">
                    <ItemGroup>
                      <_Input Include="{{Escape(Path.Combine(root, "fsharp-input"))}}/**/*" />
                    </ItemGroup>
                    <Copy SourceFiles="@(_Input)"
                          DestinationFiles="@(_Input->'$(PublishDir)/%(RecursiveDir)%(Filename)%(Extension)')"
                          SkipUnchangedFiles="true" />
                  </Target>
                </Project>
                """);
        }

        public string Root { get; }
        public string TestHostInput { get; }
        public string PackageRuntimeConfigInput { get; }
        public string OutputDirectory => Path.Combine(Root, "out");
        public string[] JsonFiles => Directory.GetFiles(OutputDirectory, "*.json", SearchOption.AllDirectories);
        public string Output(params string[] parts) => Path.Combine([OutputDirectory, .. parts]);
        public string FSharpInput(string name) => Path.Combine(Root, "fsharp-input", name);
        public string FSharpPublished(string name) => Path.Combine(Root, "obj", "fsharp-publish", name);

        public void PrepareOutput(string directory)
        {
            JsonNode? deps = JsonNode.Parse(Deps);
            Assert.IsNotNull(deps);
            JsonNode? targets = deps["targets"];
            Assert.IsNotNull(targets);
            JsonNode? target = targets["test"];
            Assert.IsNotNull(target);
            targets.AsObject().Add("test/test-rid", target.DeepClone());
            Write(Path.Combine(directory, "redist.deps.json"), deps.ToJsonString());
            Write(Path.Combine(directory, "redist.runtimeconfig.json"), RuntimeConfig);
            Write(Path.Combine(directory, "runtimes", "any", "native", "extension.targets"), "targets");
            Write(Path.Combine(directory, "runtimes", "any", "native", "extension.props"), "props");
            foreach (string name in new[] { "tool_msbuild", "tool_nuget", "tool_cli", "redist" })
            {
                Write(Path.Combine(directory, name + ".dll"), "synthetic");
                Write(Path.Combine(directory, name + ".pdb"), "symbols");
            }
        }

        public void EditDepsInput(bool changed) =>
            Write(Output("redist.deps.json"), changed ? _originalDeps.Replace("preserved", "edited") : _originalDeps);

        public (string Aot, Dictionary<string, string> Options) EvaluateProfile(Dictionary<string, string> properties)
        {
            using var collection = new ProjectCollection(properties);
            Project project = collection.LoadProject(_project);
            return (project.GetPropertyValue("_ShouldPublishDotnetAot"),
                project.GetItems("RuntimeHostConfigurationOption").ToDictionary(item => item.EvaluatedInclude, item => item.GetMetadataValue("Value")));
        }

        public void Build(Dictionary<string, string>? properties = null, bool success = true)
        {
            using var collection = new ProjectCollection(properties ?? []);
            var logger = new JsonLogger();
            SdkLayoutBuild.Run(collection, _project, Root, Targets.Split(';'), logger, () => logger.Text, success);
        }
    }

    private sealed class JsonLogger : Logger
    {
        private readonly List<string> _messages = [];
        public string Text => string.Join(Environment.NewLine, _messages);

        public override void Initialize(IEventSource source)
        {
            source.AnyEventRaised += (_, args) =>
            {
                if (args.Message is not null)
                {
                    _messages.Add(args.Message);
                }
            };
        }
    }
}
