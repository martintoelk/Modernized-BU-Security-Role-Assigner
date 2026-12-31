# Modernized BU Role Assigner — XrmToolBox plugin

Handover context for Claude Code CLI. This file is the canonical project brief; read it
before touching code.

## What this is

An XrmToolBox plugin (C# / WinForms, .NET Framework 4.8) that gives and takes Dataverse **security roles** on
**teams and users** in bulk. The screen is the shared **Mirror** design: pick on one side, tick on the other, a sentence
on top says what will happen, and only the review writes.

Built for the **modernized business units** (matrix data-access) model, where a team or user can hold security roles from
any BU. Every BU copy of a role is a row of its own, with its BU beside it. Classic business units work too, chosen by the
mode read on load rather than a manual toggle.

## Current status

Builds clean, split into `BuMatrixSecurityRoleAssigner.Core` (class library, no WinForms/XTB
dependency) and `BuMatrixSecurityRoleAssigner` (the thin XTB plugin project). Published on
NuGet.org / the XrmToolBox Tool Library as `BuMatrixSecurityRoleAssigner`; the publish workflow
passes the target version into the build so the shipped DLL's assembly version always matches
the package version. Smoke-tested against a live dev org — successful.

## File map

| File | Purpose |
|------|---------|
| `BuMatrixSecurityRoleAssigner.Core/TeamRoleAssignmentService.cs` | Team/user/role data access + add/remove logic; depends only on `IOrganizationService` |
| `BuMatrixSecurityRoleAssigner.Core/Models.cs` | `TeamItem`, `UserItem` (both implement `IAssignmentTarget`), `RoleItem`, `OperationLog` |
| `BuMatrixSecurityRoleAssigner.Core/RoleHandoff.cs` | Wire format for the message-bus handoff to "Modernized BU Security Role Inspector"; string in, string out, no WinForms/XTB types |
| `BuMatrixSecurityRoleAssigner.Core/RoleData.cs` | Everything that Load reads, in the words of the screen: roles, teams, users, and what a tick means |
| `BuMatrixSecurityRoleAssigner.Core/Sheet.cs` | State machine: data, unsaved changes and the question about them |
| `BuMatrixSecurityRoleAssigner.Core/ToolSession.cs` | State machine: which connection the lists belong to, what is running |
| `BuMatrixSecurityRoleAssigner.Core/ChangePlan.cs`, `AssignmentPlan.cs`, `AssignmentRun.cs` | The writes behind the ticks, the texts of the review, and carrying it out: batches, retries, fallback, stopping, counting |
| `BuMatrixSecurityRoleAssigner.Core/Mirror*.cs`, `BuMatrixSecurityRoleAssigner/Mirror*.cs`, `Look.cs`, `MessageDialog.cs`, `StopBar.cs`, `EnvironmentInfo.cs`, `MirrorTests.cs` | The shared Mirror design, the same in all three XrmToolBox role tools. **Don't change it here** |
| `BuMatrixSecurityRoleAssigner.Core/Generated/Entities/*.cs` | Early-bound Dataverse entity classes (`Team`, `Role`, `TeamRoles`, `SystemUser`, `SystemUserRoles`, `BusinessUnit`) — **generated, don't hand-edit**. Regenerate with `pac modelbuilder build --entitynamesfilter "team;role;systemuser;businessunit;teamroles;systemuserroles" --outdirectory "BuMatrixSecurityRoleAssigner.Core/Generated" --namespace "BuMatrixSecurityRoleAssigner.Core.Entities" --emitfieldsclasses` |
| `BuMatrixSecurityRoleAssigner.Core/BuMatrixSecurityRoleAssigner.Core.csproj` | SDK-style class library (net48) |
| `BuMatrixSecurityRoleAssigner.Core.Tests/` | xUnit test project + hand-rolled `FakeOrganizationService` double — no live org needed |
| `BuMatrixSecurityRoleAssigner/Plugin.cs` | MEF export + XTB metadata (plugin factory, tile icons) |
| `BuMatrixSecurityRoleAssigner/BuMatrixSecurityRoleAssignerControl.cs` | UI wiring + threading (`WorkAsync`), delegates logic to Core |
| `BuMatrixSecurityRoleAssigner/BuMatrixSecurityRoleAssignerControl.Designer.cs` | WinForms UI (toolbar, stop bar, Mirror view) |
| `BuMatrixSecurityRoleAssigner/BuMatrixSecurityRoleAssigner.csproj` | SDK-style project (net48, `UseWindowsForms`), references Core |
| `BuMatrixSecurityRoleAssigner.slnx` | Solution referencing all three projects |
| `BuMatrixSecurityRoleAssigner.nuspec` | NuGet package spec |
| `nuget/icon.png` | Package icon (reuses `Plugin.cs`'s `BigImageBase64` tile image) |
| `.github/workflows/publish-nuget.yml` | Manual `workflow_dispatch` — builds, packs, and pushes to NuGet.org via Trusted Publishing (OIDC) |
| `.claude/skills/nuget-checklist-publish/` | Validates the XrmToolBox Tool Library submission checklist against this repo, then publishes — see that skill for nuget/nuspec gotchas found the hard way |
| `README.md` | End-user install/build/deploy/use notes |

## Architecture & key decisions

- **Early-bound entities.** `TeamRoleAssignmentService` uses the generated classes under
  `Generated/Entities` (`Team`, `Role`, `TeamRoles`, ...) instead of magic-string entity/attribute
  names — `Team.EntityLogicalName`, `Role.Fields.BusinessUnitId`, etc.
- **N:N relationship** used for assignment is `teamroles_association` (intersect entity
  `teamroles`), via `IOrganizationService.Associate` / `Disassociate`.
- **`IAssignmentTarget`** unifies `TeamItem` and `UserItem`, so the write path doesn't care which it is.
- **One row per BU copy of a role**, sorted by name and then BU. A tick gives or takes exactly that copy. Only with classic
  BUs a role is one row (`RootRoleId`) for all its copies. Solutions hold the root copy, so that filter goes by `RootRoleId`.
- **The mode read on load decides which copy is written** (`ModernizedBuStatus`). *Modernized*: exactly the picked copy or
  an error, never another copy, because a role in another BU gives access to other data. *Classic*: only the copy of the
  own BU. *Unknown* (the setting could not be read): the picked copy first, and only on add, if Dataverse refuses that very
  role because of its BU, the target's own copy, surfaced via `OperationLog.ClassicBuDetected`.
- **Give before take.** A role that only comes from another BU than before is never gone in between, and stays where it was if
  the new one can't be given (`OperationLog.HeldBack`).
- **`Sheet`** holds the data, the unsaved changes and the open question. `SheetTests` runs every order of events up to five
  steps. Whenever data is read again, only what the user wants to change is carried over, so nobody else's change is ever
  undone. Changes don't survive another BU mode. An answer only counts if the changes are still those that were asked about.
- **A fault says little.** A batch is refused as a whole, so each role is then tried alone, unless the
  error code says that the target can't hold roles or that Dataverse is throttling. Up to
  1.0.19 one refused role swapped every other role in its batch for the target's own copy.
- **Refused or lost.** Only a fault that Dataverse itself sent is a refusal. After any other error the
  target's roles are read again, and if the change isn't there it is "not known", because it may still be
  saved. Refused adds are looked up once per target too: the host's client repeats some calls, and a
  repeat of a saved one is refused as a duplicate (`OperationLog.FoundThere`).
- **Read, ask, apply.** A review reads what the changed teams and users hold (a `Read` job, can be canceled), lays the
  changes over it, and the user confirms exactly that `ChangePlan`. `Apply` (a `Write` job) does nothing that isn't in it. The
  `Write` job starts before the question opens, so a switch while it is open cancels the change. `Apply` reads the roles
  again, and what has settled itself meanwhile is skipped.
- **Every confirmed change is counted once:** changed, failed, not known, not tried, covered
  by another copy or found there, or settled by someone else (`EveryConfirmedChange_IsCountedOnce`).
- **Stopping** is asked before each call to Dataverse, retries included. A call that was already sent is
  finished and read back.
- **`ToolSession`** is a state machine that knows which connection the lists belong to and what is
  running. XrmToolBox guards neither: `WorkAsync` starts a worker per call and leaves the tool
  usable, and a switched connection only raises `ConnectionUpdated`. The worker gets the service and
  lists captured on the UI thread, so a run stays in the environment that was confirmed. The file is
  the same, apart from its namespace, in all three XrmToolBox role tools.
- **Impersonation** changes the caller of the service that a run holds, and only raises `OnImpersonate`
  on the `ConnectionDetail`. So it clears the lists like a switch and stops the run (`WatchImpersonation`).
- **Virtual-mode lists.** The lists hold no rows and no check state; `docs/research/large-tenant-grid-performance.md` says why.
- **Paged loads report progress.** `RetrieveTeams`/`RetrieveUsers`/`RetrieveRoles` take an
  optional `progress` callback, fired once per 5,000-row page with the running count, so a
  six-figure tenant's multi-minute load doesn't sit behind a fixed "Loading..." that reads as a
  hang.
- **Role Inspector handoff (#17).** The control implements XrmToolBox's `IMessageBusHost`, and
  the **Inspect** button raises `OnOutgoingMessage` targeting
  `"Modernized BU Security Role Inspector"` (matched by the host against that tool's MEF `ExportMetadata`
  name - a rename there breaks this silently, with no compiler error). The host cold-launches
  the target if it isn't open, scopes it to the same connection, and shows its own error if the
  tool isn't installed. `OtherTool` only looks which of its two names is installed, because it was renamed. The payload
  is a **string** (`RoleHandoff`), not an object: `TargetArgument` is `dynamic`, but the two
  tools are separately built assemblies that cannot name each other's types. The button is there while exactly one
  team or user is picked. See
  `docs/research/xrmtoolbox-inter-plugin-communication.md`.
- **Taking over roles.** The Inspector sends the same format with `roles=` ids. Any tool can send a message, so
  `TakeOverRoles` uses only the ids, reads names from its own lists, only picks roles, keeps unsaved
  changes, and leaves ticks and review to the user. After a failed load they wait for the next one. It waits for a connection, a load or a running job
  (`RunWaiting`). A switch drops it.
- **Access teams** can't hold security roles and are not loaded. A refusal is caught per target and doesn't end the run.
- **Ignore agent teams.** The toolbar checkbox is on by default. When enabled, `RetrieveTeams`
  uses the supported `NotLike`/`Null` QueryExpression filters on `description` to exclude
  teams containing `power virtual agents` while retaining teams with no description;
  clearing it and refreshing includes those infrastructure teams again.
- **Paging** on all loads (`PagingInfo`, 5000/page + paging cookie) so it won't truncate large
  orgs at 5k.
- **Progress in role units.** `Apply` denominates progress in (target × role) units, not
  targets, and (dis)associates in batches of `RoleBatchSize` (10) — so the percentage and the ETA
  move *inside* a target instead of only at target boundaries (3 teams × 40 roles would otherwise
  only ever read 0/33/66%). Within a target, reports are throttled to roughly one per batch; every
  target boundary reports regardless, so a run of one role across many targets still moves. Skipped
  units count too, so it always finishes at 100%. Classic-BU warnings and per-target errors are
  aggregated to one line per target, so batching doesn't multiply the summary.
- **Threading** via `PluginControlBase.WorkAsync`; what a job needs is read on the UI thread before
  the background work; progress via `SetWorkingMessage`. Load and Review call `ExecuteMethod` directly
  (no manual connection check) so the host's own connection dialog opens when disconnected. Give it
  only a named method without overloads; the host finds it again by name (`ExecuteMethodTests`).

## Build

Needs VS 2022 or `dotnet` SDK with the **.NET Framework 4.8** targeting pack + **.NET desktop**
workload (Windows only — WinForms + net48).

```
dotnet restore
dotnet build -c Release
```

Builds both `BuMatrixSecurityRoleAssigner.Core` and `BuMatrixSecurityRoleAssigner` via
`BuMatrixSecurityRoleAssigner.sln`. Output: `BuMatrixSecurityRoleAssigner\bin\Release\` —
`BuMatrixSecurityRoleAssigner.dll` (the plugin) plus `BuMatrixSecurityRoleAssigner.Core.dll`
(its dependency, copied there automatically via the project reference).

If the XTB host is on 4.6.2, change `<TargetFramework>` to `net462` in both `.csproj` files.

> The XTB SDK package id is **`XrmToolBoxPackage`** on nuget.org, not `XrmToolBox.Extensibility`
> (that's the assembly/namespace it provides).

## Deploy

Install via XrmToolBox's own **Tool Library** (search "Modernized BU Security Role Assigner") — the
package is published on NuGet.org, no manual copying needed. To deploy a source build instead,
copy the plugin DLL **and** `BuMatrixSecurityRoleAssigner.Core.dll` into
`%AppData%\MscrmTools\XrmToolBox\Plugins`. Do **not** copy the SDK / XrmToolBox assemblies from
`bin` — the host ships those; copying them causes load conflicts.

To publish a new version to NuGet.org, use the `nuget-checklist-publish` skill rather than
running the workflow by hand — it validates the Tool Library checklist first and knows the
nuspec gotchas (icon path must use `/`, no custom `iconUrl`, `--skip-duplicate` silently no-ops
on an already-published version).

## Suggested next steps for the CLI

1. Consider a short `CHANGELOG.md`.
2. The handoff to the Inspector has been exercised successfully against a live XrmToolBox host. Taking over roles
   from it has not yet.

## Conventions

- Target Windows developers using Claude Code CLI and GitHub Copilot.
- No SDK assemblies shipped with the plugin; host provides them.
- Keep UI code in the `.Designer.cs`; logic in the control `.cs`.
- Prefer explicit, governed changes; don't guess entity/relationship names — the ones here
  (`team`, `systemuser`, `role`, `teamroles`, `systemuserroles`, `teamroles_association`,
  `parentrootroleid`, `businessunitid`, `teamtype`) are verified against the Dataverse schema.

## Agent skills

### Issue tracker

Issues live in this repo's GitHub Issues (`martintoelk/Modernized-BU-Security-Role-Assigner`), using the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

Default five-role vocabulary (`needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`). See `docs/agents/triage-labels.md`.

### Domain docs

Single-context layout — `CONTEXT.md` + `docs/adr/` at the repo root. See `docs/agents/domain.md`.

### NuGet checklist + publish

Validates the XrmToolBox Tool Library submission checklist, then publishes to NuGet.org.
User-invoked: `/nuget-checklist-publish <version>`. See
`.claude/skills/nuget-checklist-publish/SKILL.md`.

## Code comments

- Never write code comments.
- JSDoc and C# `///` may only describe functions and their parameters. Never use them to explain or excuse a decision.
