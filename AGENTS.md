# Repository Instructions

## Build and Test

Use `scripts\build.ps1` for all repository builds and test runs. Do not invoke `dotnet build` or
`dotnet test` directly — the script owns the test gate described below.

- Build: `.\scripts\build.ps1 -Configuration Debug -SkipRestore`
- Build and test: `.\scripts\build.ps1 -Configuration Debug -SkipRestore -RunTests`
- One project: `.\scripts\build.ps1 -Project DedicatedServer -Configuration Debug -SkipRestore -RunTests`
- Switch Unity game DLL target: `.\scripts\build.ps1 -Project Unity -GameTarget Windows -Configuration Debug -SkipRestore`

`-Project` accepts a project name under `src\` (`Core`, `Client`, `Server`, `Unity`, `FluentUGUI`,
`Desktop`, `Android`, `DedicatedServer`) and restricts the run to that project and its dependency
closure. Omit it to build the whole solution. Note that `Server` is the reusable library, while
`DedicatedServer` is the standalone executable.

`-GameTarget` (`Windows` or `Android`) passes `-p:GameTarget=<value>` to MSBuild so Unity-facing
projects pick the matching game DLLs under `lib\`. Omit it to use each `.csproj`'s default target.

Without `-Project`, every test project runs. With `-Project`, the script runs test projects that
transitively reference the named project (`ProjectReference` graph, not directory naming). Test
projects are discovered as directories ending in `.Test` or `.Tests` under `src\` or `tests\`.

`-RunTests` is a hard gate: no matching test project, a missing result file, or zero executed tests
all fail the build. If missing packages are reported, re-run without `-SkipRestore`.

Building `DedicatedServer` also builds its React Web UI into `src\DedicatedServer\wwwroot`. Every
other target skips it; pass `-SkipWebUI` to skip it for `DedicatedServer` as well.

## Documentation Map

Read the relevant reference(s) before making changes in these areas:

| Area | Read first |
| --- | --- |
| Shared domain vocabulary & relationships | `CONTEXT.md` |
| Unity scene flow, Player hierarchy, physics, skins, Opening, Cursor | `docs/agent/game-runtime.md` |
| State, Skin, Opening sync protocols & roster ownership | `docs/agent/state-synchronization.md` |
| Room rules, membership generation, scoped packets & ordering | `docs/agent/room-system.md` |
| UI facades (`IMultiplayerClient`, `IMultiplayerServer`, `IGameManager`, `MultiplayerCore`) & `Desktop` / `Android` hosts | `docs/agent/ui-facade.md` |
| Standalone `DedicatedServer`, observation service, `/api/v1` & React Web UI | `docs/agent/dedicated-server.md` |

## Collaboration Guidelines

- When encountering something you do not understand or cannot resolve, ask clarifying questions
  instead of repeatedly guessing and experimenting.
- UI hosts (`Desktop`, `Android`) access multiplayer business through `IMultiplayerClient` and
  `IMultiplayerServer`, and read scene state / in-game object references from `IGameManager`.
  `MultiplayerCore` owns the DI container lifecycle. Add business capabilities to the existing
  facades and game references to `IGameManager` instead of introducing new service roots.
- Treat Unity object names and casing in `docs/agent/game-runtime.md` as exact. Do not infer object
  or component responsibilities from names alone; confirm them from code, runtime inspection, or the
  user.
- Keep each document within its boundary:
  - `CONTEXT.md`: domain vocabulary and relationships only.
  - `docs/agent/game-runtime.md`: Unity runtime hierarchy, components, coordinate spaces, and
    verified in-game behavior.
  - Update the relevant document as new facts are confirmed.
- Treat the current 3-object `PlayerState` (`Player` / `Slider` / `Handle` at 60 Hz) as a verified
  baseline, not an immutable final design; keep state sampling and application easy to iterate on.
