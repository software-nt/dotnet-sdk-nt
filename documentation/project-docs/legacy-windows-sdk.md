# Experimental legacy Windows SDK configuration

`LegacyWindowsHost=win_nt5` is a private, opt-in SDK layout profile for Windows
2000 SP4 x86. Build it on a supported modern Windows host:

```powershell
.\build.cmd -c Release -arch x86 /p:LegacyWindowsHost=win_nt5
```

This configures the managed SDK tools. It does **not** turn the ordinary SDK
redist into a working Windows 2000 distribution by itself. The layout still needs
the separately built legacy runtime and native hosts, source-built MSBuild
and selected Roslyn toolset. These components must agree on architecture and framework
versions. Selected NT4 x86 workflows are also qualified below. The `win_95` profile
composes experimental Windows 95/98 x86 inputs. Its selected SDK workflows are
qualified on Windows 98 below. The v11 Windows 95 installation is independently
hash/inventory verified and passes info, console creation, offline restore,
direct C# compilation/execution and a full MSBuild rebuild with the normal
analyzers. Run, publish, the published apphost and shutdown also pass, completing
all eight basic workflow categories. Nine fresh VB/F# template, offline restore,
Release build, execution and shutdown controls also pass. The F# build retains
two existing NETSDK1187 locale-name warnings and has no errors. The C# rebuild
takes about 11.6 minutes on the tested Win95 VM. Broader workflow qualification
and bulk-job reliability are tracked separately.
x64 SDK composition remains unqualified.

## Experimental Windows 95/98 composition

`LegacyWindowsHost=win_95` is one shared profile for Windows 95 and Windows 98.
Supply matching Win9x native hosts, runtime, three helper DLLs and the private
runtime pack through the same component interface described below. This profile
requires the pack even for framework-dependent development: its SDK target copies
the app-local `win95_xmm.dll` beside generated application hosts. The composer
also places that helper beside the muxer, versioned hostfxr/workers, MSBuild,
Roslyn launchers and apphost templates. Keep native `win95_bcrypt.dll` and
`win95_ucrt.dll` with the shared runtime and runtime-pack assets.

The native helper DLLs require normal runtime version resources for publication.
The component planner rejects native images above PE baseline 4.0 and missing
helpers, including when another NT profile's facades were supplied accidentally.
Use short installation roots and keep expanded paths below 250 characters where
possible; this does not add general long-path support to Windows 9x.

The source-composed v9 profile passes 52 selected SDK workflow checks on both
Windows 11 and Windows 98: console/VB/F# template, offline restore, build and run;
published, self-contained, trimmed and managed single-file outputs; local tools;
FSI; semantic formatting; watch-help; solution reference graphs and library pack.
Eight additional source-only generator/analyzer positive and negative controls
pass on each system using the profile's default compiler mode. V10 changes only
the formatter client to preserve its original constructor signature; seven
formatter checks pass on each system with that artifact. These checkpoints do
not establish complete SDK or workload support. Windows 98 has unresolved
intermittent startup/shutdown failures; its first v9 VB template startup timed
out and a separately recorded retry passes. Windows 95's v6 SDK ran basic
development commands, and the complete v9 installation is independently
hash/inventory verified, but its original fresh v9 template creation exits -1.
The later native fault maps to an overflowing CoreCLR CopyContext fallback during
GC thread restoration. A bounded copy now passes source/destination guard-page
controls and fresh template creation with normal intrinsics on 95/98/11. The
same source-built CoreCLR passes 16 forced compacting collections while two
workers check floating-point state on all three systems. Original SDK DLLs were
restored and independently verified; this does not yet qualify a fresh full SDK
or runtime pack. No intrinsic default changed. Larger bulk jobs also fail or
stall, including a native control outside managed .NET code.

Polling watch (`--no-hot-reload`) passes live edit/rebuild/restart, isolated
Ctrl+C, owned-process exit, source restoration, pipe EOF and shutdown checks on
Win98 and Windows 11 with three temporary source-built components. The
[watch entry point](../../src/Dotnet.Watch/dotnet-watch/Program.cs) normalizes its
SDK root before MSBuild registration. Its
[process-group helper](../../src/Dotnet.Watch/Watch/Utilities/ProcessUtilities.cs)
also accepts Win9x's signed high-bit native IDs while preserving NT validation
and rejecting group zero everywhere. The rebuilt CoreLib avoids duplicate-object
registered waits on Win9x. Fresh source-composed v11 includes these fixes and
the bounded-context CoreCLR. The archive and separate Win98 installation verify
all 5,461 files, and 60 fresh Win98 workflows pass. Independent Win95 recovery
preserved and repaired one mismatched file, then checked all hashes and the exact
inventory again. Its original copy exit remains unknown; later byte/workflow
qualification does not relabel that job as successful. Fresh formatter controls
pass seven cases each on Win98/11. A fresh Win98 watch attempt failed and its
verbose retry passes; the original failure remains unresolved. Windows 11 also
retains intermittent loader/shutdown failures despite passing retries. Broader
Win95 workflows, Hot Reload and Win95 live watch are not qualified.

The NT4 CoreCLR follow-up also preserves live FP/SIMD state during x86 thread
redirection. A native probe shows that NT4 GetThreadContext reports extended-state
success without filling XMM registers; Windows 2000/11 fill the seeded state.
The original GC fixture passes thirteen ordinary NT4 processes (208 forced
compacting collections) and three host controls with the corrected CoreCLR,
without a debugger, logger or GC override. All six host SDK/MTP controls pass
with that component, including discovery, positive/negative reports and shutdown;
the original host DLL is restored. A later complete NT4 context3 SDK archive
independently verifies all 5,453 files and the corrected private runtime pack.
It passes fifty host controls, including languages, isolated publication, tools,
Hot Reload/restart watch and MTP. The two additional updated BCL implementations
match the source-built Windows outputs and qualified Win9x v11 bytes. Native
NT4 scheduler and restore-helper ABI/stack-growth controls also pass and are
cleaned up. The user reports AAW's directory/compression checks fixed; the large
guest SDK batch still awaits disk headroom, and its original SDK DLL remains
verified unchanged. See `research/dotnet/sdk-nt4-context-composition/README.md`.

The private Win9x profile defaults `UseSharedCompilation` to `false`, while keeping
explicit project settings. Compiler servers need NT identity and named-pipe
facilities; ordinary local compiler processes work. Actual Win9x CLI invocations
also default to one MSBuild node with multithreaded routing disabled. Otherwise
modern MSBuild would isolate unannotated tasks in sidecar processes requiring
those unsupported facilities. Explicit user settings remain visible; parallel
and isolated-task modes are not qualified on 9x. NT/current-Windows defaults are
unchanged. Server enumeration returns no supported servers on actual Win9x, so
`dotnet build-server shutdown` reports no running servers.

The private linker carries all nine Win9x runtime options. Its configurable task
factory lets compatible CoreCLR linker tasks run in process. Tool shims copy
`win95_xmm.dll` from their private apphost template into the shim directory;
identical existing helpers retain their timestamps, and differing files are
rejected rather than replaced. A shared helper remains after uninstall because
other shims can still need it. The optional ASP.NET shared-framework composition
input is also needed by current dotnet-watch; supplying it is not ASP.NET server
qualification on these operating systems.

Runtime prerequisites include Unicode attribute and long-name fallbacks,
normalization of repeated separators used by SDK exclusions, redirected UTF-8
console input/output, Win9x mapped-file flushing, and bounded-memory public checksums.
Memory-loaded assemblies also require the implicit executable-mapping fallback
to recognize Win98/ME as well as Win95.
The checksum option supplies no general crypto, keyed hashing, signing or TLS
backend. Exact producer, archive, guest readback, workflow and retained failure
receipts are in `research/dotnet/sdk-win95-composition/CURRENT-SDK-STATUS.md`.

Semantic formatting additionally requires the selected Roslyn MSBuild component.
On actual Win9x its .NET build host uses anonymous child stdin/stdout pipes with
a bounded readiness handshake; named-pipe servers are unavailable. Other systems
and .NET Framework/Mono retain their existing named-pipe transport. Build the
component from the SDK's pinned Roslyn revision with matching shipping assembly
identities, rather than mixing arbitrary newer Roslyn assemblies. The optional
component input replaces only dotnet-format's client and .NET build-host DLLs;
contracts, dependency manifests, runtime configs and desktop hosts are preserved.
Keep the selected component's constructor signatures compatible as well as its
assembly identity and references.

## Composing a portable SDK

Supply `LegacyWindowsSdkComponentsFile` to compose a separate installation during
`GenerateInstallerLayout`. This file is an MSBuild props file containing explicit
component paths, for example:

```xml
<Project>
  <PropertyGroup>
    <LegacyWindowsRuntimeVersion>12.0.0</LegacyWindowsRuntimeVersion>
    <LegacyWindowsHostLayoutPath>C:\inputs\host-layout</LegacyWindowsHostLayoutPath>
    <LegacyWindowsHostFxrLayoutPath>C:\inputs\hostfxr-layout</LegacyWindowsHostFxrLayoutPath>
    <LegacyWindowsRuntimeLayoutPath>C:\inputs\runtime-layout</LegacyWindowsRuntimeLayoutPath>
    <LegacyWindowsMSBuildPath>C:\inputs\msbuild-managed</LegacyWindowsMSBuildPath>
    <LegacyWindowsRoslynToolsetPath>C:\inputs\tasks\netcore</LegacyWindowsRoslynToolsetPath>
    <LegacyWindowsAppHostTemplatePath>C:\inputs\apphost.exe</LegacyWindowsAppHostTemplatePath>
  </PropertyGroup>
</Project>
```

```powershell
.\build.cmd -c Release -arch x86 /p:LegacyWindowsHost=win_nt5 /p:LegacyWindowsSdkComponentsFile=C:\inputs\SdkComponents.props
```

`LegacyWindowsSdkOutputPath` defaults to
`artifacts/bin/redist/<Configuration>/dotnet-legacy`. The normal SDK runtime/host
layout and apphost producer are retained. The selected source Roslyn toolset is
used by the existing Roslyn publisher. Legacy MSBuild assemblies, native hosts and
runtime are composed into the separate output.

The component directories are producer outputs, not arbitrary installed SDKs:

| Property | Required layout |
| --- | --- |
| `LegacyWindowsHostLayoutPath` | Runtime `dotnet-host.proj` `PublishToDisk` root, including `dotnet.exe` |
| `LegacyWindowsHostFxrLayoutPath` | Runtime `dotnet-hostfxr.proj` `PublishToDisk` root with `host/fxr/<version>/hostfxr.dll` and both NT5 startup workers |
| `LegacyWindowsRuntimeLayoutPath` | CoreCLR shared-runtime `PublishToDisk` root with `shared/Microsoft.NETCore.App/<version>/` |
| `LegacyWindowsMSBuildPath` | Source-built managed MSBuild output containing MSBuild, Build, Framework, Tasks, Utilities and StringTools assemblies |
| `LegacyWindowsRoslynToolsetPath` | Core compiler toolset directory containing task DLL/targets and `bincore/`; Roslyn's `CopyFilesForDebugging` packaging target can produce it |
| `LegacyWindowsRoslynMSBuildPath` | Optional dotnet-format component root with `Microsoft.CodeAnalysis.Workspaces.MSBuild.dll` and `BuildHost-netcore/Microsoft.CodeAnalysis.Workspaces.MSBuild.BuildHost.dll`; both must retain the SDK's assembly identities |
| `LegacyWindowsVSTestPath` | Optional pinned VSTest CLI component root with the CoreUtilities and CommunicationUtilities DLLs and `Extensions/Microsoft.VisualStudio.TestPlatform.Extensions.Trx.TestLogger.dll`; all three must retain the SDK assembly identities |
| `LegacyWindowsAppHostTemplatePath` | Bindable NT5 x86 native apphost template |

`LegacyWindowsHostFxrVersion` defaults to `LegacyWindowsRuntimeVersion` and may be
specified when the hostfxr directory version differs. Directory version labels
must correspond to the supplied inputs; they do not establish official releases.
SDK and runtime major/minor bands must match, as must CoreLib's assembly version.
The planner checks required files, managed identities, x86 PE headers, the runtime
RID, profile options and selected Roslyn toolset bytes. These checks cannot prove
that every native import/API is supported; qualify the resulting SDK on the target OS.

The producer copies packs, templates and manifests from the ordinary bundled
layout, selects only the supplied shared runtime/hostfxr, and replaces x86 apphost
pack templates. It aligns runtime MSBuild copies while retaining SDK reference
assemblies under `ref/`. Native MSBuild/csc/vbc/VBCSCompiler launchers are generated
under the intermediate directory with explicit app-relative SDK-root lookup, then
copied into the legacy layout. The ordinary apphost generator keeps its defaults.

Copy planning compares file contents, so touched inputs do not rewrite identical
outputs, and changed bytes are repaired even when sizes/timestamps match. A file
list tracks only producer-owned outputs; removed inputs remove their old outputs,
while unrelated files are retained. Input/output directory overlap is rejected.

This target does not build the external components, replace native libraries in
unqualified packs, qualify additional shared frameworks, or redirect the normal
SDK archive/installer targets. Standard archives and installers still use the
ordinary layout.

### Optional NuGet.Common producer

`LegacyWindowsNuGetCommonPath` optionally selects a source-built `NuGet.Common.dll`
for the SDK's CoreCLR tools. Its assembly name, version, culture and public-key
token must match the SDK's existing assembly, and it must support an x86 process.
Build against the SDK's pinned NuGet dependency revision; matching identity alone
does not prove API compatibility. The separate desktop tools retain their own
.NET Framework assembly. Leaving the property unset preserves the bundled file.

This supports the NuGet folder-resolution fix needed on NT4, where Program Files
and application-data environment variables can be absent while Windows still
reports valid known-folder paths. NuGet owns this fallback. SDK composition only
selects the explicitly supplied fixed producer; it does not change the machine's
environment or NuGet package cache.

### Optional VSTest producer

`LegacyWindowsVSTestPath` selects only the three runtime assemblies listed above.
Build the SDK's pinned microsoft/vstest revision and take these files from the
`Microsoft.TestPlatform.CLI` package's `contentFiles/any/net10.0/` directory.
The planner validates the managed identities and rejects overlapping input/output
directories before publishing any copy plan. Leaving the property unset keeps the
bundled components. Other test extensions, manifests and reference assemblies are
unchanged.

This input carries the negative-process-ID parser, Win9x accept-worker and TRX
run-user fixes. It does not change a test project's separately restored testhost:
projects also need compatible `Microsoft.NET.Test.Sdk`/testhost packages. Replacing
the SDK console copy cannot repair every historical testhost package; do not
rewrite the shared NuGet cache.

On actual Windows 9x, the SDK disables optional VSTest artifact post-processing
because it cannot create the private user-owned artifact directory. Ordinary test
execution and loggers, including TRX reports, remain enabled. NT and modern hosts
retain their existing environment-controlled behavior. This does not enable MTP's
named-pipe controller or qualify optional code-coverage/data-collector features.

### Optional ASP.NET Core dependency for SDK tools

`dotnet watch` requires `Microsoft.AspNetCore.App` in addition to CoreCLR. To carry
that dependency in the composed installation, set both
`LegacyWindowsAspNetCoreLayoutPath` and `LegacyWindowsAspNetCoreVersion` in the
components props file. The path is a producer layout root containing
`shared/Microsoft.AspNetCore.App/<version>/`; the version has no default. Use the
matching x86 framework consumed by the SDK build, not an arbitrary installed
framework or a second CoreCLR. Its files are copied unchanged and included in the
owned archive inventory. Omission retains the CoreCLR-only composition; it does
not make watch's required framework optional at runtime.

The planner checks the framework's manifest identity/RID, its CoreCLR dependency,
the selected runtime band, required managed identities and every DLL's x86 PE32
header. Tool runtime configs must not require a newer or different-band ASP.NET
Core framework. Those configs may retain JSON comments/trailing commas. Input
overlap, missing components and incompatible versions fail before output copies
or stale-file cleanup. Warm copies preserve identical files and timestamps.

This supplies a dependency for managed SDK tools. Optional native IIS files retain
their producer's OS baseline; including the framework does not qualify IIS,
ASP.NET serving, modern TLS, or every framework API on old Windows. Consumer
applications still need their explicit legacy runtime settings. Current evidence
and remaining qualification are recorded in
`research/dotnet/sdk-shared-framework-composition/README.md`.

### Portable archive

Add `/p:BuildLegacyWindowsSdkArchive=true` to the build command to produce a
separate ZIP and adjacent `.sha256` file. `LegacyWindowsSdkArchivePath` defaults to
`artifacts/packages/<Configuration>/Shipping/dotnet-sdk-<version>-win_nt5-x86.zip`
and may be overridden. This requires the explicit components file above.

`GenerateLegacyWindowsSdkArchive` runs after composition and archives exactly its
owned-file inventory, without a containing directory. Unowned files in the output
(such as caches and local test fixtures) are excluded. Warm builds compare the ZIP
entry set and contents to the inventory; identical archives and checksums keep
their timestamps. Missing or damaged archives and changed inputs are repaired.
Invalid inputs or a failed replacement preserve the previous archive. Extract the
ZIP into a separate directory and qualify that installation on the intended OS;
this target does not implement an MSI or install shared machine state.

### Console publishing with a private runtime pack

Optionally set `LegacyWindowsRuntimePackArchive` in the components props file to
a source-built `Microsoft.NETCore.App.Runtime.win-x86` NuGet package. Build that
package from the matching NT5 native/managed inputs with the runtime project's
`LegacyWindowsHost=win_nt5` packaging option. Do not use a stock Microsoft runtime
package for this purpose.

Composition reads the package identity/version and expands it into a content-hash
subdirectory under the build intermediates. It validates the framework/RID,
manifest completeness and every runtime asset against the selected shared-runtime
and hostfxr producer bytes. The two producer-generated framework JSON files are
also checked for the selected TFM/RID. Required NT5 workers/facades must be present.
The final SDK contains the validated pack under `packs/`, including its normal data
files. Repeated extraction repairs intermediate files without rewriting identical
final SDK files.

A separate copy of `Microsoft.NETCoreSdk.BundledVersions.props` imports the private
runtime-pack defaults. The ordinary SDK's props remain unchanged. For self-contained
or single-file `win-x86` CoreCLR projects in this SDK's current framework band, the
runtime pack selects the bundled private package. Framework-dependent single-file
apps retain the normal default shared-framework version; only their runtime-pack
version changes. An unset `DisableTransitiveFrameworkReferenceDownloads` defaults
to `true` for these cases so
unreferenced ASP.NET/Desktop runtime packs do not require downloads. Explicit
settings, `RuntimeFrameworkVersion` properties and framework-reference version
metadata retain their existing precedence. Other framework bands/RIDs,
ordinary framework-dependent builds, NativeAOT and explicitly labeled runtime references
keep their ordinary selection.

With that component supplied, a normal console project can run
`dotnet restore -r win-x86 -p:SelfContained=true` and
`dotnet publish -r win-x86 --self-contained true --no-restore` without private-version
or transitive-download overrides in the project. The application should select its
own runtime options; invariant globalization remains the supported baseline.
A private pack's version label can differ from the installed shared runtime, but
must remain in its major/minor band and contain matching producer bytes.

Framework-dependent console apps can also use `dotnet publish -r win-x86
--self-contained false -p:PublishSingleFile=true`. The normal ILLink analyzer
package normally needs a package cache or feed. The optional profiled linker
component below supplies it through the SDK's offline feed. Both normal
in-memory assemblies and `IncludeAllContentForSelfExtract=true` are qualified with
a bundled project dependency and embedded resource. Framework-dependent compression
retains the ordinary SDK's `NETSDK1176` rejection.

Self-contained console apps can use the same command with `--self-contained true`.
The profile selects the ported dynamic apphost and keeps the private pack's native
runtime files beside the executable. This lets the startup workers import those
DLLs before CLR static TLS initialization. Managed assemblies load from the bundle;
this is not a physically one-file deployment. No research-only project overrides
are needed. Only matching native assets from the selected private pack are changed;
custom single-file hosts retain their own behavior.

The dynamic CoreCLR cannot load compressed bundled assemblies, so this mode rejects
`EnableCompressionInSingleFile=true` with `LEGACYSDK1001`. Native bootstrap extraction
needs an embedded runtime host or another bootstrap design. Consequently,
`IncludeNativeLibrariesForSelfExtract=true` and `IncludeAllContentForSelfExtract=true`
produce `LEGACYSDK1002` for self-contained apps. Framework-dependent extraction
retains its qualified behavior described above. These private-profile diagnostics
follow the profile's existing target-level errors, rather than adding public SDK
resource codes.

This qualification covers ordinary self-contained console apps (including an
isolated child), framework-dependent single-file apps, and self-contained managed
bundles with external native files, on Windows 2000 and Windows 11. Self-contained
ASP.NET/Desktop, NativeAOT SDK publishing, native ReadyToRun, native Windows PDB
reading, and other native workload tools remain unqualified. The optional native PDB reader retained by the
runtime producer has a newer OS baseline and is not exercised by these tests.

### Optional source-built linker package

Set `LegacyWindowsILLinkPackArchive` to the matching source-built
`Microsoft.NET.ILLink.Tasks` package, alongside `LegacyWindowsRuntimePackArchive`.
Build the runtime repository's ILLink.Tasks package with `LegacyWindowsHost=win_nt5`
to give its standalone linker the invariant-globalization, legacy-clock,
EventSource and public-input hashing profile. Ordinary linker builds retain their
usual configuration. The package is copied unchanged; do not edit an installed
package cache or signed third-party archive.

Composition validates package identity/band, the core managed tool assemblies and
the standalone runtime profile, then adds the package to `library-packs`. Ordinary
SDK offline-cache targets already add that folder to restore sources. The private
props record its version and the private target selects it for the current
framework band; other bands and explicit runtime-version overrides retain their
existing resolver behavior. Runtime/linker archive hashes isolate generated props
in build intermediates. Final output ownership and archive inventory include the
package.

With this component, an invariant console project using `PublishTrimmed=true`
can restore and publish for `win-x86` without package-version, task-path or private
project overrides. Tests use an empty configured package-source list and a fresh
cache, verify removal of an unused type from metadata, and run plain and bundled
trimmed apps with SDK roots removed and a system-only PATH. Linker warnings still
need normal application-level attention; arbitrary reflection-dependent apps are
not guaranteed to be trim-safe.

## Runtime settings

The layout uses the following settings in both generated source configs and the
finalized bundled tool configs:

| Runtime option | Value |
| --- | --- |
| `System.Runtime.UseLegacyWindowsCompatibility` | `true` |
| `System.Globalization.PredefinedCulturesOnly` | `false` |
| `Microsoft.Build.EnableLegacyWindows` | `true` |

The `win_95` tool profile additionally sets
`System.Diagnostics.Process.UseToolhelpSnapshot` to `true` and
`System.Threading.ThreadPool.UseWindowsThreadPool` to `false`. The runtime mode
selects old-OS clock, culture, tracing, hashing, directory and handle fallbacks
without forcing them on modern kernels. Explicit individual overrides remain
available. Earlier frozen SDKs and the standalone linker package retain their
documented explicit settings; changing a config alone does not update CoreLib.

Applications select their target independently of the SDK tool host:

```xml
<PropertyGroup>
  <LegacyWindowsTarget>win_95</LegacyWindowsTarget>
</PropertyGroup>
```

Accepted values are `win_95`, `win_nt4`, `win_nt5`, `win_nt6` and `windows`.
Current-band x86 builds default to the composing SDK's host profile. The shipped
composition currently includes only the selected legacy host's template/pack and
the modern template; other targets require their own matching components. Missing
assets produce private `LEGACYSDK1004`/`LEGACYSDK1005` diagnostics, and invalid
target/band/RID combinations produce `LEGACYSDK1003`. The existing AOT profile
workflow remains separate. Modern and x64 cross-targeting require their own
runtime/host assets and qualification.

The apphost input cache invalidates owned launcher intermediates when the selected
template changes, so switching targets in the same obj directory cannot retain an
older launcher. Source templates and unchanged warm builds retain their timestamps.

These settings select existing port behavior; they do not add implementations of
missing operating-system APIs. In particular, the hashing fallback does not supply
modern TLS or package-signature verification. Configuration of a bundled tool is
not evidence that all of that tool's features work on the target OS.

The profile disables the unqualified NativeAOT CLI library by default. An explicit
`_ShouldPublishDotnetAot=true` is rejected, as are unknown profiles, non-Windows
targets and architectures other than x86. Ordinary builds do not acquire these
runtime settings or change their NativeAOT selection.

## Layout behavior

`src/Layout/LegacyWindows.props` owns the profile and validation.
`UpdateRuntimeConfig.HostConfigurationOptions` applies typed options while retaining
unrelated JSON and existing framework retargeting. The task uses the same boolean,
integer and string conversions as the SDK runtime-config generator.

Every participating copy target reads its original config and writes only the
final result. This includes Roslyn, dotnet-format, VSTest, the CLI/MSBuild/NuGet
entry points, F#, in-repository SDK tools and dotnet-watch. The NuGet console
package config also finalizes from its original package input, so changing the
profile cannot leave stale options behind a timestamp-based copy. `RetargetTools` remains
an unstamped repair pass. The existing `testhost-*.runtimeconfig.json` exclusion
is retained because testhost has its own framework-selection contract.

## Focused validation

After rebuilding the repository, run the task and actual-target integration tests:

```powershell
.\.dotnet\dotnet.exe scripts\RunTests.cs -- --project test\sdk-tasks.Tests\sdk-tasks.Tests.csproj --configuration Release --filter "FullyQualifiedName~UpdateRuntimeConfigTests|FullyQualifiedName~SdkJsonLayoutTests|FullyQualifiedName~LegacyWindowsSdkLayoutTests|FullyQualifiedName~SdkAppHostLayoutTests"
```

The integration tests cover default and profiled layouts, unsupported combinations,
unmodified package inputs, typed options, preservation of unrelated settings and
warm-build timestamp stability. Composition tests additionally cover selected component
mapping, input rejection, portable apphost arguments, same-metadata corruption,
missing outputs, stale owned files and failed validation preserving existing outputs.
The profile and composition target files are deployed through
`test/UnitTests.proj` for Helix execution.

Target qualification also requires assembling the matching native and managed
components and executing the SDK on the actual legacy OS. A successful modern
host build or JSON test alone does not qualify the assembled SDK.

## NT4 native-host prerequisite

Runtime's independent `CLR_CMAKE_LEGACY_WINDOWS_HOST=win_nt4` and native-library
profiles now build x86 NT4 hosts/compression. A research layout passes CLI info,
MSBuild tasks, C# compilation/execution, C#/VB launcher startup, Fisl, the CoreCLR
probe, 36 API groups and compression on NT4 SP6 and Windows 11. The managed SDK
layout, hostfxr/shared-runtime/runtime-pack producers and separate SDK/archive
composition now also accept `win_nt4`. They require its matching native components
and `winnt4` facade DLLs. Required native inputs use PE OS/subsystem versions no
newer than 4.0 for NT4 or 5.0 for NT5; both facade DLLs are required even when the
optional runtime pack is omitted.

Both source-composed x86 SDK profiles now pass forty selected offline workflow
checks each on their target OS (NT4 SP6 or Windows 2000 SP4), with matching Windows
11 controls. These cover C#/VB/F#, self-contained/trimmed/managed-bundle publishing,
local tools, FSI and semantic formatting. Four additional live-watch checks per
profile/OS verify edit, restart, source restoration and Ctrl+C cleanup.
The full SDK task project passes 264 tests with two Linux-only skips. Both final
warm builds preserve all 5,455 product/archive bytes and timestamps.

NT4 needs the source-built NuGet folder fallback selected by
`LegacyWindowsNuGetCommonPath`, plus MSBuild's legacy native-attribute prefix gate
extended to NT4. The independent directory-normalization fix also remains. These
are focused native query fixes, not general long-path support. Components must
match the SDK's pinned revisions; the checkpoint uses the NuGet 8.2 dependency
revision rather than substituting the NuGet.Client main checkout's 8.3 build.
Exact archive hashes, scoped host-test prerequisites, retained failed receipts and
AAW boundaries are recorded in
`research/dotnet/sdk-shared-framework-composition/SDK-NT4-NT5-CHECKPOINT.md`.
This qualifies the selected workflows, not the entire SDK, ASP.NET/IIS or online
package trust. NT6/x64 composition remains unqualified; the runtime host guide records
subsequent experimental 9x SDK composition and measured workflow results.

The CLI skips Visual Studio workload inventory before NT5 because its Global
mutex namespace and supported VS setup installations are absent. MSBuild requires
the existing explicit `Microsoft.Build.EnableLegacyWindows` switch to accept NT4;
the ordinary OS minimum remains unchanged. Runtime supplies NT4 long-name expansion
and its ANSI code-page query needed by compiler startup. In-process MSBuild works;
its optional server still has an unqualified Global-mutex boundary. For explicit
in-process testing, the current CLI switch is `DOTNET_CLI_USE_MSBUILD_SERVER=false`.

`research/dotnet/sdk-nt4-host/README.md` records the exact qualification, preserved
failed receipts, source/commit boundaries and the next integration steps. This
is a private .NET 12 main experiment, not an NT4 SDK distribution or vendor support.

The broader tooling follow-up found a general multithreaded MSBuild bug: relative
project references could be shortened against the process sentinel CWD before
being anchored to the task's project directory. Resolving first fixes the false
MSB3202. Six new regression cases and 38 surrounding task cases pass on Windows
11; an NT4 old/new component probe confirms the fix. Updated source-composed
archives pass their forty-case Windows 11 controls, and the new Windows 2000 SDK
passes forty workflows, eight generator/analyzer controls and both source-only
xUnit/VSTest and xUnit v3/MTP matrices. The later NT4 context3 SDK passes
fifty guest and host controls, including MTP and live watch. A separate VSTest
follow-up identifies closed inherited standard input in the native relay; the
corrected, rebound MSBuild launcher passes discovery and positive/negative tests
on NT4. Complete SDK packaging of that host correction is being qualified. These later results and exact
artifacts are in `research/dotnet/sdk-nt4-tooling/README.md`; the earlier checkpoint
above describes its explicitly named archives, not every current source change.

### Current native-host and complete NT5 SDK follow-up

Legacy native relays now treat only `ERROR_INVALID_HANDLE` while duplicating a
standard handle as an absent stream; all other failures remain errors. NT4's
additional VSTest fixture exposes this in a separately bound MSBuild launcher.
Rebinding that launcher passes discovery, positive/negative tests and shutdown
on NT4. All temporary overlays are restored. Focused five-case native-host
startup controls also pass on Windows 95/98 and Windows 11; those systems
tolerate the original deliberately closed-input case, so only NT4 reproduces it.

A complete source-composed NT5 SDK with matching corrected hosts/templates and
private runtime pack passes 76 ordinary controls on both Windows 2000 and
Windows 11: C#/VB/F#, self-contained/trimmed/single-file publishing, local tools,
FSI, semantic formatting, MTP, VSTest, actual watch edit/restart/cancellation,
parallel diamond-project graphs in `.sln`/`.slnx`, packing, source generators and
analyzer positive/negative/recovery cases. The reports check expected test counts. All 5,453 SDK hashes
and the exact inventory match independently before and after guest testing.
The retained first NT5 publication fixture failure required correcting NT4-only
facade names in the test; it did not require a product change. See
`research/dotnet/sdk-nt5-stdio-composition/README.md` for exact artifact/provenance,
the long first build-group lifetime and the later server-cleanup control.

The corresponding complete NT4 archive passes all 76 guest and Windows 11
controls, including VSTest discovery and positive/negative cases, twelve parallel
project-graph/solution/pack controls and eight generator/analyzer recovery cases. After the
deployed AAW worker fix, normal guarded application of all twelve replacements
and the private-pack delta succeeds, including the formerly refused deep Host
template. Full independent readback matches all 5,453 hashes and the exact
inventory before testing, after the first 56 cases and again after all 76.
Earlier refusals/rollbacks
remain preserved in `research/dotnet/sdk-nt4-context-composition`.
Win95's unchanged v11 SDK now passes 60 ordinary categories, including twelve
solution/project-graph cases and eight generator/analyzer negative/recovery controls.
Its four-project `.sln` full rebuild takes about 26 minutes within a distinct
bounded control; the `.slnx` build is incremental. Its earlier intermittent native/Win16
faults remain unresolved. These are selected private
legacy profiles, without qualification of online package trust or native SDK
workloads, and do not change ordinary platform support or CPU/GC defaults.


## Bundling independent application targets

`LegacyWindowsTarget` selects an application's minimum Windows profile separately
from the SDK tool-host profile: `win_95`, `win_nt4`, `win_nt5`, `win_nt6`, or
`windows`. A composing SDK can include multiple matching x86 bundles through
`LegacyWindowsApplicationTarget` items in its components file:

```xml
<ItemGroup>
  <LegacyWindowsApplicationTarget Include="win_nt4">
    <RuntimeIdentifier>win-x86</RuntimeIdentifier>
    <RuntimePackArchive>C:\inputs\nt4\Microsoft.NETCore.App.Runtime.win-x86.12.0.0-private.nupkg</RuntimePackArchive>
    <RuntimeLayoutPath>C:\inputs\nt4\runtime-layout</RuntimeLayoutPath>
    <HostFxrLayoutPath>C:\inputs\nt4\hostfxr-layout</HostFxrLayoutPath>
    <AppHostTemplatePath>C:\inputs\nt4\apphost.exe</AppHostTemplatePath>
  </LegacyWindowsApplicationTarget>
</ItemGroup>
```

Each runtime/hostfxr layout is its producer's `PublishToDisk` root. The target
pack must match those native and managed bytes exactly, use a distinct package
version in the SDK's runtime band, and match its declared profile/RID. The SDK
host's private runtime-pack configuration is required. Duplicate profiles or pack
versions, mismatched contents, unsupported RIDs, missing metadata and overlapping
input/output paths fail before a layout plan is returned.

The composer extracts additional packs into content-hashed intermediate caches,
records their profile/version catalog, adds adjacent apphost aliases, and retains
the stock modern apphost and the SDK host's own runtime. Native image validation
uses the selected application's PE baseline. A bundled 9x target also supplies its
startup helper beside the application template. Warm builds repair damaged caches
and same-timestamp output corruption; removing a component retires its owned
output files. These paths are tracked for cleaning.

NT6 native hosts use ordinary dynamic loading with PE 6.1 headers and the existing
post-Windows-7 API adapters. Its runtime pack needs the allocation facade, with
standard version resources, and uses system CNG. It omits pre-Vista startup workers
and RNG facades. The `CLR_CMAKE_LEGACY_WINDOWS_HOST=win_nt6` native build and NT6
application bundles are separate from the SDK tool-host profiles currently allowed
by `LegacyWindowsHost` (`win_95`, `win_nt4`, `win_nt5`). All new bundles here are x86;
x64 still needs separately built components and qualification.

The source composition fixtures have 166 passes, including real target
execution, cache repair and removal. SDK20 independently verifies all 6,045
archive/extracted files and four private packs. Its 60 Windows 11 controls cover
all five choices, selected runtime bytes, exact runtimeconfig versions and modern
culture/process identity. Final NT4/NT5 publications pass 32 guest API controls
across NT4, Windows 2000 and both XP guests, with every original fixture restored.
The identical NT6 pack also passes a fresh eight-mode Windows 7 application test.
The actual SDK20 additionally passes 20 Windows 2000 target-selection/build/publish
commands, with full SDK readback before testing and after restoring its baseline.
It builds all five choices and publishes all four private legacy packs; NT6 and
modern outputs are compile-only controls on Windows 2000. A fresh NT4-pack app
also passes eight XP x64 API modes, totaling 48 final legacy pack API checks.

Qualification found two native prerequisites: NT6 hosts need a precise-clock
fallback on Windows 7, and x86 NT4/NT5 resident-module checks must account for
XP x64's System32/SysWOW64 paths. A separate general SDK cache fix includes
resolved runtime-framework identity/version metadata in the runtimeconfig input
hash; its regression verifies version changes and unchanged-build timestamps.
These pack controls are separate from the broad SDK16 tool-workflow checkpoint
below. Exact artifacts, receipts and retained failed controls are in
`research/dotnet/sdk-win95-composition/target-selection/APPLICATION-TARGET-BUNDLES.md`.
They do not qualify native x64, native workloads, online trust or every SDK command.

## Cross-profile runtime baseline

The application-target hierarchy requires the 9x profile to run on Windows
95/98, NT4 and later NT; NT4 need not run on 9x, while 9x/NT4/NT5 run on NT5.
A matching source-built x86 Win9x runtime and ordinary bound apphost now pass
focused controls on Windows 95/98, NT4, Windows 2000, XP x86/x64, Windows 7 and
Windows 11. Process APIs, codecs, sockets and checked FP/SIMD/exception state
during GC are covered. Windows 7 and Windows 11 also pass AVX2/YMM state checks;
four older NT guests explicitly skip that unavailable ISA. Every final guest
runtime byte is checked independently. No GC or ISA override is used.

The corrections remove static Tool Help loader dependencies, select Win9x
process handling only on an actual Win9x kernel, reuse older NT queries, preserve
socket inheritance flags, and restore complete native saved contexts on NT5+.
Win95 keeps its software XMM backend and bounded exception-frame handling.
Normal DLL loading remains first; a DLL-search update is not treated as proof
that the UCRT is installed. Exact inputs, failures, tests and qualification limits
are in `research/dotnet/sdk-win95-composition/win9x-on-nt4/README.md`.

These components are not in frozen SDK v12. The private SDK now has a
`LegacyWindowsTarget` selector, preserves stock modern apphost templates, and
adds OS-aware runtime defaults to selected legacy applications. Frozen SDK16
supplies the 9x and modern x86 templates plus a matching 9x runtime pack. SDK20
adds the independent NT4/NT5/NT6 bundles described above; native x64 qualification
remains separate. Unsupported or missing combinations fail explicitly instead of
selecting the SDK host's pack.

`System.Runtime.UseLegacyWindowsCompatibility` retains native culture/ETW on
Vista and later, native clocks and CNG SHA on Windows 8 and later, and NT
enumeration on actual NT. Generic handle null checks use an explicit check when
compatibility mode is enabled, preserving behavior on newer NT as well. CoreCLR
reads this bootstrap choice from immutable native runtime configuration: taking
AppContext monitor locks here recurses through the handles used by inflated locks.
Specify `System.Runtime.InteropServices.UseExplicitGCHandleChecks` in runtimeconfig
or a RuntimeHostConfigurationOption to override it; managed AppContext.SetSwitch
is not the configuration path for this bootstrap option.

The final eight-system runtime matrix has 98 passes, with all original guest DLLs
restored and independently checked. SDK16 independently matches all 5,463 archive,
producer and private-pack files. Fresh Windows 2000 and Windows 7 installations
match every expected hash and their exact inventory before execution. The SDK
passes 96 Windows 11 and 92 Windows 2000 workflow checks, plus 21 Windows 7
application/API/publication checks. These cover automatic defaults, languages,
isolated trimming/single-file publishing, local tools, semantic formatting,
parallel solutions, generators/analyzers and both source-built test runners on
Windows 2000/11. The Windows 11 application controls also switch default/modern
targets in the same intermediate directory and verify self-contained hashes.

The native muxer/apphost use the ordinary in-process path on Vista and later,
preserving Process.Start().Id and the managed child's Environment.ProcessId.
Older or unknown kernels retain startup-TLS workers. All four parent/child
muxer/apphost combinations pass on Windows 11, and all seven guests pass native
startup checks with their original test hosts restored. The retained SDK15
Windows 11 trimming hang/server fallbacks are absent from the completed SDK16
host controls. Other fresh SDK profiles, live watch, x64, external ETW/profilers,
native workloads and full AOT still need separate qualification. Offline signed
test-package restore warnings do not qualify online package/certificate trust.

SDK target tests additionally cover explicit overrides, scope/architecture errors
and same-directory apphost target switching with equal-timestamp templates (145
passes). The new native hosts allow ordinary modern apphosts to load the private
FXR/runtime, while retaining startup TLS workers below Vista. Exact evidence,
retained failures and remaining work are in
`research/dotnet/sdk-win95-composition/target-selection/README.md`.

## SDK21 follow-up qualification

The default shared-9x SDK now starts on NT4 even when its installation path uses
DOS aliases. The 9x CoreCLR resolver exposes its existing `GetLongPathNameW`
fallback when NT4 lacks that kernel export. All 6,045 SDK21 installation hashes
and the exact inventory match before 21 NT4 consumer checks: info, restore/build,
framework-dependent APIs, self-contained publication, published APIs and shutdown.
Current broader NT4 tooling tests remain separate from the earlier standalone
NT4 SDK's 76-check matrix.

[The implicit Windows template binding](../../src/TemplateEngine/Microsoft.TemplateEngine.Orchestrator.RunnableProjects/ConfigModel/TemplateConfigModel.cs)
now supplies the conventional `Windows_NT` value when the `OS` environment
variable is absent, including on Windows 9x. This makes Windows template
conditions work and removes the binding warning. Explicit environment values
and template-defined symbols retain precedence; it does not change the reported
kernel identity. [Binding/configuration tests](../../test/TemplateEngine/Microsoft.TemplateEngine.Orchestrator.RunnableProjects.UnitTests/BindSymbolTests.cs)
and actual Windows 11/98 CLI controls verify the behavior and original-DLL
restoration on the guest.

The separately identified SDK16 installation on Windows 98 also passes language,
publishing, local-tool, semantic-formatting, serial solution and generator/analyzer
workflows. Parallel MSBuild worker nodes require NT identities/named-pipe servers
and are unsupported on 9x; ordinary serial builds pass. MTP's `dotnet test`
controller also requires named-pipe servers. Running the MTP test executable
directly passes discovery, successful tests and deliberate failure/report checks.
VSTest discovery fails with a security error and is not qualified on 9x.
These are 9x limits; the SDK retains the NT paths on NT4 and later.

SDK21 passes 60 Windows 11 target/API controls and 40 default-pack API controls
on Windows 2000, Windows 98, both XP guests and Windows 7. Those application
controls do not establish full fresh SDK21 installations on every guest. Fresh
Windows 95 qualification remains blocked on guest filesystem recovery; earlier
SDK11 results do not qualify SDK21. Evidence and remaining work are recorded in
`research/dotnet/sdk-win95-composition/target-selection/SDK21-CHECKPOINT.md`.

## SDK22 formatter and workflow checkpoint

An absolute DOS-alias project path could suppress semantic-format diagnostics on
NT4 and Windows 11 while whitespace formatting still ran.
[Workspace discovery](../../src/Dotnet.Format/dotnet-format/Workspaces/MSBuildWorkspaceFinder.cs)
now normalizes absolute inputs as well as relative inputs, including the search
directory, so MSBuild source paths and analyzer configuration paths agree. Three
[file/directory regressions](../../test/dotnet-format.UnitTests/MSBuild/MSBuildWorkspaceFinderTests.cs)
first fail against the old implementation; all 14 owning tests pass afterwards
with no warnings/errors. Actual CLI controls cover all long/DOS-alias SDK and
project combinations on Windows 11, plus semantic apply/readback on NT4/2000.
This is a general formatter fix, independent of the legacy targets.

SDK22 differs from SDK21 in exactly that formatter DLL; its other 6,044 files and
four private runtime packs are identical. The combined component-qualified NT4
matrix passes 96 checks: consumer APIs, language tooling, parallel solutions,
generators/analyzers, MTP, VSTest, local tools, semantic formatting, isolated
self-contained/trimming/single-file publication and live watch. Fresh Windows
2000 consumer/formatting/live-watch checks total 37. Earlier SDK16's full 92-case
Windows 2000 matrix remains separately recorded. Every final SDK22 file hash and
the exact inventory match on both NT guests after the main workflows.

The fresh Windows 98 SDK22 installation also matches all 6,045 file hashes and
the exact inventory. Its 55 new controls cover consumer APIs and self-contained
publishing (21), C#/VB/F# templates and compilers, FSI and SDK entry points (19),
offline local tools and semantic-format/apply/readback (12), and live-watch
restore/restart/shutdown (3). Template creation no longer emits
the implicit-OS binding warning. Watch explicitly uses polling with hot reload
disabled and verifies source restoration, owned process cleanup and pipe EOF.
These results remain separate from SDK16's earlier broader Win98 matrix.

Actual hot reload and restart pass on Windows 11, Windows 2000 and NT4 with
automatic application defaults. Tests use exclusive hidden consoles and verify
updated behavior, source restoration, all owned process exits and pipe EOF.
These are real live-watch checks, beyond command help. No native x64 SDK,
WindowsDesktop, ASP.NET serving/IIS, native workload or full SDK-driven AOT claim
is implied. Fresh Windows 95 qualification still needs guest filesystem recovery.
Version-specific receipts, Win98 status, remaining limits and cleanup are in
`research/dotnet/sdk-win95-composition/target-selection/SDK22-CHECKPOINT.md`.

## Locked-page flush quota follow-up

Fresh SDK22 installations on Windows 7 and XP x86 also match all 6,045 hashes and
their exact inventories, then pass 56 workflow controls each. Both actual hot
reload and restart pass. The observer permits bounded 75/60-second startup/edit
waits for cold VM builds; process, PID, source-restoration and EOF assertions are
unchanged. Win7 tests retain native globalization. The supplied patched XP guest
exposes one processor to .NET; these results do not prove vanilla XP API availability.

An additional source-built CoreCLR corrects an XP x64 FSI launch failure in the
legacy write-buffer flush fallback. `VirtualLock` failed with locked-page quota
error 1453, causing the existing fail-fast path. On that exact error, the fallback
now increases the process minimum working set by one page and retries once;
the locked page and both protection changes remain mandatory. Working-set APIs
are dynamically resolved, preserving older loader requirements. The separate
9x, NT4 and NT5 implementations receive the same correction. Other failures remain
fatal. This follows the documented [VirtualLock quota model](https://learn.microsoft.com/windows/win32/api/memoryapi/nf-memoryapi-virtuallock).

All 60 native controls pass across x86/x64, including original quota failures,
successful recovery, overflow, missing APIs, unsuccessful retries and retained
fatal paths. The rebuilt Win95 CoreCLR passes eight XP x64 controls: original
FSI execution, a simple script, correct failing-script diagnostics, plain/event
managed launchers, four-worker server-GC/handle/emit stress, MSBuild and shutdown.
No debugger, startup hook or GC/ISA override is used in that qualification.
The original SDK22 CLR and F# inputs are restored and independently hash-checked.
The corrected CLR `fcaa5ffc196a0e45fbd2112a020eb44f8fe47cad967503c63ab7f336b76028c2` is now
composed and qualified in SDK23, as recorded below.
See `research/dotnet/sdk-win95-composition/target-selection/sdk22-fsi-xp64-investigation/README.md`
for the original failures, controls and exact receipts. No global OS settings,
worker policy or VM snapshots were changed.

## SDK23 integrated qualification

The quota correction is now in a complete source-composed SDK and separate
9x/NT4/NT5 private runtime packs, with their matching frozen CoreLib/JIT/host
inputs. SDK23 contains 6,045 files (764,393,244 bytes); its archive SHA256 is
`5b0aec47afb8cbc3736de3efbe4c7af4010945ca2e577fdfe63e7ce0ce05074e`.
All producer/archive/extracted file bytes and the four private packs match.
The source SDK build has zero errors and the same 24 existing warnings.

The complete product passes 79 Windows 11 controls, 52 on Windows 98, and
56 each on Windows 2000, Windows 7 and XP x64 (x86 SDK). These cover generated
application defaults, common runtime APIs, publication, C#/VB/F# compilers, FSI,
semantic format and local tools; the 56-control sets include real hot reload and
restart. The rebuilt NT5 pack separately passes eight API modes on Windows 2000
and XP x64. The NT4 pack passes eight API modes on NT4.

The full NT4 SDK is installed at the user-authorized `S:\DotnetScratch\D23`,
using the new NTFS scratch volume. It passes 18 integrated commands, including
F#, 9x/NT4 self-contained publication, exact selected-pack identities/native CLR
bytes and a complete post-workflow file/inventory readback. The archive and
bootstrap utility use ordinary C:-workspace AAW uploads/client hash checks; S:
is outside AAW's file API and is checked by the source-qualified readback
utility. The original C: SDK is preserved. AAW configuration was not changed.

All 60 strengthened native controls pass, and complete 9x/NT4/NT5 x86 plus NT5
x64 compatibility translation units compile. The first NT4 build exposed a
resolver-helper error hidden by the original isolated stub; the corrected NT
copies use their normal direct dynamic-lookup pattern. No GC/ISA defaults were
changed. Isolated x64 probes do not imply x64 9x/NT4 product support.

XP x86 passes 52 ordinary controls and a fresh hot-reload/restart workflow, but
its first watch build hit an unexplained Roslyn `0xC0000096` exception. Four
SDK22/23 direct compiler controls pass; the original failure remains retained
as intermittent. Windows 95 again hit a Kernel32 dialog during read-only
transport auditing before .NET execution. It recovered after an authorized
reset/automatic ScanDisk; verified-bootstrap/in-process audit is being tried.
The in-process Windows 95 audit also hit Kernel32 after more than 4,000 files,
so a transport-only cause is unproven. Its current VM has 480 MiB/one CPU and no
explicit file-cache limit. A host-only cache-cap proposal is prepared, without
changing guest settings. The Win98 polling observer also has a retained marker-
move failure and a passing timestamp-instrumented rerun. These outstanding
issues keep the goal active. Historical Win95 results do not
qualify SDK23. Native x64 SDK, desktop UI, ASP.NET serving and native workloads
are not implied by these x86 checks. See
`research/dotnet/sdk-win95-composition/target-selection/SDK23-CHECKPOINT.md`
for exact receipts, retained failures, storage and cleanup boundaries.

## SDK24 architecture-specific library inputs

Razor compilation exposed an x64-optimized regex assembly in the x86 SDK23
framework. Its managed IL had folded `IntPtr.Size` to eight, although the x86
CoreLib correctly reports four. A fresh x86 framework rebuild fixes the reduced
compiled-regex control; the unchanged SDK23 still reproduces the failure.
Earlier passing workflows do not establish that SDK23 supports every SDK task.

When composing a runtime from prebuilt libraries, pass
`UseRuntimeLibraryProjectReferences=false` and set
`LibrariesSharedFrameworkBinArtifactsPath` to a frozen directory containing
only the target architecture's framework DLLs, with a trailing path separator.
CoreLib retains its separate input path. The normal project-reference build
remains the default. `BuildProjectReferences=false` alone still collects project
output paths; `UseRuntimeManagedProjectReferences` controls CoreCLR artifacts
and does not select the library source. Missing or empty prebuilt inputs fail.

SDK24 and all four private packs use 180 frozen x86 framework assemblies, with
all corresponding publisher/package hashes checked. Their native hosts, CLR,
JIT and CoreLib inputs are preserved. The archive contains 6,045 files and its
SHA256 is `a42b45f2bf96ccac2cd2249d9409738d635dc6e16b62e26242e3c0fe6dbf79ee`.

The full SDK passes 79 standard plus 52 advanced Windows 11 controls, and
56 standard/watch plus 40 advanced Windows 2000 controls. These include real
hot reload/restart, isolated/trimmed/single-file publication, project graphs,
generators/analyzers, local tools/formatting and actual VSTest/MTP discovery,
positive tests and deliberate failures with checked report counts. Both also
pass Razor compilation/publication and a public-API regression app for compiled
regexes, dynamic methods, expressions and file-local types.

NT4's complete SDK at `S:\DotnetScratch\D24` passes 18 integrated commands,
both 9x/NT4 self-contained outputs, Razor and the regression app, plus six
VSTest and six MTP commands with report counts. Its MSBuild server warning
retains the working in-process fallback. AAW now uses
`S:\AgentAccessWorker\workspace`. Saved C: tracker paths were reconciled
with live status and baseline hashes; no bootstrap overlay or AAW configuration
change was required. The obsolete transport archive was removed after readback.

Windows 7 and both XP guests pass 56 workflow controls each, including both
live-watch modes. XP x64 runs the x86 SDK under WoW64. Windows 98 passes 55
standard/polling-watch controls and 28 serial graph/generator/analyzer and
publication controls. All 6,045 SDK hashes and 817 payload directories match
again after the workflow batches on all seven of these systems. The Windows
98 observation timeouts were reconciled by exact accepted request identities;
the successful commands were not replayed.

On Windows 98, MTP discovery, passing tests and a deliberate failure work via
`dotnet run`, with independently read XML counts. The dedicated `dotnet test`
controller and existing MTP MSBuild hook still require unavailable named pipes.
The SDK's newer HTTP gateway uses Windows HttpListener/HTTP APIs and is not a
simple 9x alternative. See
`research/dotnet/sdk-win95-composition/target-selection/SDK24-WIN9X-TEST-RUNNERS.md`
for working commands and the precise transport boundary.

The regression app also passes 36 assertions on Windows 95 and 98 using a
separate 198-file runtime checked before and after execution. Windows 95's
current result remains runtime-only; fresh full-SDK qualification is pending.
Its cache-cap experiment still awaits explicit approval; no system setting
changed. The earlier intermittent watch failures also remain unexplained. See
`research/dotnet/sdk-win95-composition/target-selection/SDK24-CHECKPOINT.md`
for exact scopes, packaging regression controls, provenance and remaining work.
