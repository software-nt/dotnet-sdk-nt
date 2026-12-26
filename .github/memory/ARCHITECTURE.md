---
coverage: Product boundaries, major components, process entry points, and build and distribution flow
---

# Architecture

`dotnet/sdk` produces the managed and Native AOT portions of the `dotnet` CLI, the
MSBuild SDK logic that builds .NET projects, related tools and templates, and the
layout that combines those components into a runnable SDK. The complete local product
is assembled under `artifacts/bin/redist/<configuration>/dotnet`; see the
[`redist` project](../../src/Layout/redist/redist.csproj) and its
[layout imports](../../src/Layout/redist/targets/Directory.Build.targets).

## Ownership Boundaries

Symptoms visible through `dotnet` CLI are not necessarily implemented here. Establish the
owning component before updating the SDK.

| Repository | Owns |
| --- | --- |
| [`dotnet/runtime`](https://github.com/dotnet/runtime) | CLR and Mono, the BCL, native host/muxer and apphost, runtime/reference packs, NativeAOT, and ILLink |
| [`dotnet/roslyn`](https://github.com/dotnet/roslyn) | C# and Visual Basic compilers, compiler diagnostics, compiler servers, and compiler code generation |
| [`dotnet/fsharp`](https://github.com/dotnet/fsharp) | F# compiler and F#-specific tooling |
| [`dotnet/msbuild`](https://github.com/dotnet/msbuild) | MSBuild engine, evaluation/execution semantics, logging, and core tasks |
| [`NuGet/NuGet.Client`](https://github.com/NuGet/NuGet.Client) | Restore, package resolution, protocols, and NuGet-owned MSBuild tasks |
| [`dotnet/project-system`](https://github.com/dotnet/project-system) | Visual Studio-specific project-system behavior |
| [`dotnet/dotnet`](https://github.com/dotnet/dotnet) | VMR synchronization and integrated product build; normal component development remains in the owning repository |

Do not infer ownership from a diagnostic ID or generated code alone. C# and Visual Basic
compiler diagnostics and compiler-emitted code belong to Roslyn, but analyzers and source
generators belong to the repository that implements them, such as `dotnet/runtime` for
runtime-library generators or `dotnet/sdk` for SDK analyzers.

## Key Abstractions

### Shared CLI Definition Tree

[`DotNetCommandDefinition`](../../src/Cli/Microsoft.DotNet.Cli.Definitions/Commands/DotNetCommandDefinition.cs)
is the command registry. [`Parser.cs`](../../src/Cli/dotnet/Parser.cs) attaches managed
or AOT actions to that common tree. Keep definitions dependency-light and AOT-safe;
managed-only behavior is excluded from the AOT build with `#if !CLI_AOT`.

### MSBuild SDK Import Pair

A project using `Sdk="Microsoft.NET.Sdk"` imports
[`Sdk.props`](../../src/Tasks/Microsoft.NET.Build.Tasks/sdk/Sdk.props) before project
evaluation and [`Sdk.targets`](../../src/Tasks/Microsoft.NET.Build.Tasks/sdk/Sdk.targets)
after it. Those files select language and cross-targeting imports, then compose the
shipping targets and tasks. Specialized SDKs expose the same `Sdk.props`/`Sdk.targets`
shape; see [API_MAP.md](API_MAP.md#msbuild-sdk-entry-points).

### `dotnet watch` Browser-Tool Activation

`dotnet watch` owns browser-tool availability. The browser authenticates the provider with
an RSA public key that the build pins into the application, so **the executable
browser-tools JavaScript must come from the application's own build output and never from
the provider being authenticated**; downloading the client from that provider would make
the authentication meaningless.

The *build* owns the keypair.
[`EnsureHotReloadBrowserToolsKey`](../../src/StaticWebAssetsSdk/Tasks/EnsureHotReloadBrowserToolsKey.cs)
creates an RSA-2048 pair per project into `obj/<configuration>/<tfm>/HotReload/`,
writing `browser-tools-key.public.json` (base64 `SubjectPublicKeyInfo`) and
`browser-tools-key.private.json` (raw `RSAParameters` components, portable to .NET
Framework). Neither file is a static web asset. A valid, matching pair is reused so
rebuilds stay incremental; anything missing, malformed, mismatched or cleaned regenerates
both halves. `dotnet watch` reads the private half back through
[`SharedSecretBuildOutputs`](../../src/Dotnet.Watch/HotReloadClient/Web/SharedSecretBuildOutputs.cs)
— derived from the project's evaluated `IntermediateOutputPath`, not from a filesystem
search. A **per-project** provider in
[`BrowserRefreshServerFactory`](../../src/Dotnet.Watch/Watch/Browser/BrowserRefreshServerFactory.cs)
binds before application launch so its address can be passed through startup environment
variables. It does not require the key yet: each `/connect` request loads and validates
the current pair, imports the private key only long enough to decrypt that browser's
credential, and then disposes it. Consequently ordinary `dotnet run` can perform the
build, concurrent connections may harmlessly read the same pair, and a later connection
naturally observes key rotation after `Clean`.
There is deliberately **no** watch-to-MSBuild property flow: a key the provider handed to
the build would let the provider authenticate itself. The private key never leaves the
`obj` folder and the watch process; the 32-byte secret the browser generates is never
persisted and travels only RSA-OAEP encrypted as the WebSocket subprotocol.

[`Microsoft.NET.Sdk.StaticWebAssets.HotReload.targets`](../../src/StaticWebAssetsSdk/Targets/Microsoft.NET.Sdk.StaticWebAssets.HotReload.targets)
turns that key into build-only static web assets under
`obj/<configuration>/<tfm>/HotReload/`: the SDK-specific activation initializer, the
[browser-tools client](../../src/StaticWebAssetsSdk/Targets/HotReload/HotReload-browser-tools.js),
and a configuration module generated from a
[checked-in template](../../src/StaticWebAssetsSdk/Targets/HotReload/HotReload-browser-tools.config.js.template)
that pins the public key and the fixed `/_framework/dotnet-browser-tools` route. The assets
are `AssetKind=Build` with `CopyToPublishDirectory=Never`, are tracked through `FileWrites`
(including both key files, so `Clean` removes key material), and are written only when their
content changes so that the stable key keeps rebuilds incremental. Publish output contains
none of them. Apps that disable `StaticWebAssetsEnabled`, `JSModulesEnabled` or
`EnableHotReloadInRuntimeConfigDevFile` cannot receive browser tools. That existing SDK
property defaults to `true` for Debug builds and is the only build-time generation gate;
`dotnet watch` does not inject a browser-tools-specific MSBuild property. When generated,
the initializer first fetches
`/_framework/dotnet-browser-tools/hot-reload-settings.json` with `Cache-Control: no-store`
semantics and imports the configuration module only when the response contains
`{ "hotReload": true }`. The watch provider owns that enabled response; the ASP.NET Core
runtime/host owns the disabled fallback for non-watch launches. The SDK and `dotnet watch`
do not emit that fallback. Watch does not activate the client by mutating an application
file.

For hosted WebAssembly applications, the browser-facing client project owns the key,
initializer and configuration assets. The launching server consumes those referenced
assets and hosts the forwarding route, while `dotnet watch` reads the client project's
deterministic private-key output. This avoids competing host/client keys.
The [Web SDK](../../src/WebSdk/Web/Targets/Sdk.Server.targets) marks server-owned
browser-tools assets `AssetMode=Local`, which the shared
[reference-export predicate](../../src/StaticWebAssetsSdk/Tasks/Data/StaticAssetsManifest.cs)
excludes regardless of project mode. WebAssembly-owned browser-tools assets keep `All`
so the hosted client's server can consume them.

The [WebAssembly SDK](../../src/WasmSdk/Sdk/Sdk.targets) and the
[Web SDK](../../src/WebSdk/Web/Targets/Sdk.Server.targets) opt in by naming their asset
prefix and initializer
([WebAssembly module](../../src/WasmSdk/Sdk/HotReload/Microsoft.NET.Sdk.WebAssembly.HotReload.lib.module.js.template),
[Blazor Web module](../../src/WebSdk/Web/Targets/HotReload/Microsoft.NET.Sdk.BlazorWeb.HotReload.lib.module.js)).
The WebAssembly initializer signals the Hot Reload agent through the watch-private
`__DOTNET_WATCH_BROWSER_TOOLS` runtime configuration variable rather than a shared global
or the legacy `__ASPNETCORE_BROWSER_TOOLS` switch, and must not capture globals at module
evaluation because Blazor runs every `onRuntimeConfigLoaded` before any `onRuntimeReady`
and does not guarantee initializer load order. On .NET 10+ the same initializer loads the
SDK Hot Reload agent and publishes its apply functions on the browser-tools rendezvous
object; there is no second agent initializer. .NET 9 is the single exception: its runtime
creates the Hot Reload agent only when `__ASPNETCORE_BROWSER_TOOLS` is set, so the
initializer is generated from a template whose gate the targets substitute for that target
framework version alone. MVC and Razor Pages responses are activated
by
[`BrowserRefreshTagHelperComponent`](../../src/Dotnet.Watch/Web.Middleware/BrowserRefreshTagHelperComponent.cs),
which does not run for `.razor` root components. Activating more than once is harmless:
module imports are cached per URL and the browser client keeps its own injection sentinel.

Application hosts reach the provider through the shared
[`BrowserToolsForwarder`](../../src/Dotnet.Watch/Web.Middleware/BrowserToolsForwarder.cs),
which
[`WebApplicationAppModel`](../../src/Dotnet.Watch/Watch/AppModels/WebApplicationAppModel.cs)
installs through the hosting-startup path. The forwarder relays the provider's pre-upgrade
HTTP error status for a rejected WebSocket handshake and reports 502 for everything else,
including a provider that never answered. Standalone WebAssembly projects need both paths:
[`BlazorWebAssemblyAppModel`](../../src/Dotnet.Watch/Watch/AppModels/BlazorWebAssemblyAppModel.cs)
adds a gateway reverse-proxy route to the provider through `ReverseProxy__*`
environment variables, because the Blazor Gateway is a separate YARP host that does not
activate ASP.NET Core hosting startups, and keeps the inherited hosting-startup
configuration because older target frameworks are served by `blazor-devserver`, an ordinary
ASP.NET Core host.

The provider serves no JavaScript. Its HTTP surface is the `/connect` WebSocket,
`/clear-cache`, and the non-executable `/hot-reload-settings.json` availability response;
see
[`BrowserRefreshServer.HandleRequestAsync`](../../src/Dotnet.Watch/HotReloadClient/Web/BrowserRefreshServer.cs).
There is no session descriptor, protocol version negotiation, HTTP replay endpoint, or wire
level generation id: replay is serialized on the authenticated WebSocket, which sends the
current snapshot first and releases live messages only after the browser acknowledges it.
That gate is per connection, so the provider fans out to connected browsers in parallel and
one slow or unacknowledged browser cannot delay delivery to the others. All supported target
frameworks use this contract; there is no parallel legacy
response-rewriting path. The one legacy route that survives,
`/_framework/blazor-hotreload`, is answered locally by the injected middleware with an empty
update array purely because the .NET 9 WebAssembly runtime probes it during initialization;
it is never forwarded and never carries deltas.

### Resolver Plugins

MSBuild loads [`DotNetMSBuildSdkResolver`](../../src/Resolvers/Microsoft.DotNet.MSBuildSdkResolver/MSBuildSdkResolver.cs)
to select an SDK installation and
[`WorkloadSdkResolver`](../../src/Resolvers/Microsoft.NET.Sdk.WorkloadMSBuildSdkResolver/WorkloadSdkResolver.cs)
to resolve workload-provided SDKs. Resolver state must be thread-safe and work in both
.NET MSBuild and Visual Studio/.NET Framework hosts; see
[`src/Resolvers/AGENTS.md`](../../src/Resolvers/AGENTS.md).

### Redist Composition

[`redist.csproj`](../../src/Layout/redist/redist.csproj) creates build-ordering edges to
the CLI, tasks, resolvers, specialized SDKs, workloads, tools, templates, and analyzers.
Its `Bundled*.targets` files declare what ships, while `Generate*.targets` files control
layout and packaging. This is composition, not the normal home for product behavior.

The private [legacy Windows profile](../../documentation/project-docs/legacy-windows-sdk.md)
adds an optional separate portable layout through
[`GenerateLegacyWindowsSdkLayout.targets`](../../src/Layout/redist/targets/GenerateLegacyWindowsSdkLayout.targets).
It consumes explicit published runtime/host outputs and source-built MSBuild/Roslyn,
while retaining the normal SDK runtime/host layout and apphost producer. Ownership of
those components stays in their source repositories; composition does not build or
port them. The opt-in `GenerateLegacyWindowsSdkArchive` target consumes that
composition inventory to publish a separate exact-file ZIP and checksum; it does
not redirect ordinary SDK packaging. Optional runtime-pack composition validates
a source NuGet package against those producer outputs and bundles it under `packs`.
A separate SDK props copy imports `LegacyWindowsRuntimePack.targets` to select that
pack for current-band self-contained and single-file CoreCLR projects. Its
`LegacyWindowsTarget` selection is separate from the SDK tool host; generated
target-pack items select the private version by profile/RID, and missing assets
fail explicitly. The planner preserves the ordinary modern apphost and adjacent
profile aliases. An input cache invalidates owned apphost intermediates when a
target change would otherwise be hidden by equal timestamps. Current packaged
qualification is x86. Optional `LegacyWindowsApplicationTarget` items supply
independently validated apphost/runtime-pack bundles. The pack-config task emits
content-hashed extraction paths and a profile/version catalog; the layout planner
validates each bundle against its producer and selected PE baseline before adding
aliases and pack files. SDK tool-host selection and its runtime stay unchanged.
NT6 bundles use native dynamic loading and omit pre-Vista workers; x64 and wider
VM qualification remain separate work.
Legacy apps receive OS-aware runtime defaults before the runtimeconfig input
cache, preserving explicit properties/items. AOT and unrelated framework/RID
workflows retain their own selection. For `win_95`, the private pack is required: the props identify the selected host
profile, and its targets also copy the app-local XMM helper to framework-dependent
apphost build/publish output. Its targets default to local compilation while
retaining explicit `UseSharedCompilation` settings. The CLI's
[`build-server provider`](../../src/Cli/dotnet/BuildServer/BuildServerProvider.cs)
does not enumerate unsupported servers on an actual Win9x OS; NT discovery stays
unchanged. The composer places that same helper beside native SDK launchers and
apphost templates; native implementation stays in runtime. A
framework-dependent bundle retains the normal shared-framework version while
selecting the private runtime pack. For self-contained managed bundles, the profile
uses the ported dynamic apphost and retains matching private native assets outside
the bundle; compression and native extraction require a future embedded-host port.
Custom hosts and ordinary SDK metadata retain their selection. An optional
source-built, profiled ILLink package is validated and copied unchanged into
`library-packs`; the ordinary SDK offline-cache targets supply that restore source,
and the private current-band defaults select the package version. Explicit optional ASP.NET Core
layout/version inputs supply watch's shared-framework dependency. The
[`composition planner`](../../src/Tasks/sdk-tasks/GetLegacyWindowsSdkLayout.cs)
validates its x86 identity, band, minimum dependency versions and tool requirements
before copying it unchanged; native IIS and server behavior need separate target
qualification.
An explicit optional `LegacyWindowsNuGetCommonPath` selects an identity-matched
source-built NuGet.Common for the CoreCLR SDK, retaining the desktop assembly.
The folder fallback stays in NuGet.Client; this planner only composes its output.

## Primary Build Flow

1. The native host selects an SDK. The managed CLI starts in
   [`Program.Main`](../../src/Cli/dotnet/Program.cs), while supported Native AOT paths
   start in [`NativeEntryPoint`](../../src/Cli/dotnet-aot/NativeEntryPoint.cs).
2. Before telemetry or parsing, the Native AOT path resolves the versioned SDK directory
   and registers its generated-string resource provider. The default external-localized
   mode reads existing managed satellite assemblies as data; the experimental
   external-all mode strictly preflights managed neutral owners before the AOT commit
   point. [`AotResources.targets`](../../src/Cli/dotnet-aot/AotResources.targets) owns
   ILC resource placement, and the [NativeAOT design](../../src/Cli/dotnet-aot/DESIGN.md#localized-resource-modes)
   owns the lookup and fallback contract. The shared runtime is compiled into
   [`Microsoft.DotNet.Cli.CoreUtils`](../../src/Cli/Microsoft.DotNet.Cli.CoreUtils),
   while the analyzer-only
   [`Microsoft.DotNet.Cli.Resources.Generator`](../../src/Cli/Microsoft.DotNet.Cli.Resources.Generator)
   emits the generated accessors without adding a runtime assembly.
3. Both paths use the shared command tree. The managed parser attaches handlers;
   unsupported AOT operations continue in the managed CLI.
4. Built-in commands execute their handlers. Unmatched managed commands are resolved as
   external `dotnet-*` commands, with file-based C# execution as another fallback.
5. Build-family commands forward to MSBuild. MSBuild loads the SDK resolvers, then imports
   `Sdk.props`, evaluates the project, and imports `Sdk.targets`.
6. Shipping targets invoke SDK tasks and integrate compiler, NuGet, runtime, and workload
   artifacts owned by this and adjacent repositories.
7. The repository build compiles the components first, then the redist project copies them
   into the runnable SDK layout.

## Lifecycle Boundaries

The CLI has three equal entry points: managed CLI, Native AOT CLI, and MSBuild logger.
Code reachable from the logger must not assume `Program.Main` initialized process-wide
state. Treat `BuildStarted`/`BuildFinished` as request boundaries; `Shutdown` ends one
logger instance, not necessarily the process. The canonical details are in
[`src/Cli/AGENTS.md`](../../src/Cli/AGENTS.md#sdk-process-entry-points).

When telemetry is enabled, each entry point uses the process-wide
[`InternalMicrosoftTelemetry`](../../src/Cli/dotnet/Telemetry/InternalMicrosoft/InternalMicrosoftTelemetry.cs)
coordinator. The coordinator is a telemetry adapter over
[`Microsoft.DotNet.Cli.InternalMicrosoft`](../../src/Cli/Microsoft.DotNet.Cli.InternalMicrosoft),
an AOT-compatible library that implements classification without referencing
OpenTelemetry. Its
[`InternalMicrosoftDetector`](../../src/Cli/Microsoft.DotNet.Cli.InternalMicrosoft/InternalMicrosoftDetector.cs)
runs asynchronously. Individual mechanisms implement
[`IInternalMicrosoftDetectionProvider`](../../src/Cli/Microsoft.DotNet.Cli.InternalMicrosoft/Internal/InternalMicrosoftDetectionProvider.cs);
the detector filters and stages providers, then owns deadlines, result selection, and
caching. The coordinator maps the result to telemetry tags, enriches completed activities
without blocking them, and uses a bounded wait before each entry point ends its owning
activity during normal completion. Signal shutdown skips the detector wait.
The adapter does not emit separate detector-health activities. Managed and Native AOT
hosts reference the detector assembly through their project dependency graphs; only the
telemetry adapter remains in the AOT shared-source closure.

Managed and Native AOT command execution share
[`ProcessLifecycle`](../../src/Cli/Microsoft.DotNet.Cli.Utils/ProcessLifecycle.cs) for
Ctrl+C, SIGTERM, and process-exit cancellation.
[`ProcessReaper`](../../src/Cli/Microsoft.DotNet.Cli.Utils/ProcessReaper.cs) separately
coordinates signal forwarding and cleanup for child processes.
