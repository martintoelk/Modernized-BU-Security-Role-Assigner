# Modernized BU Security Role Assigner — XrmToolBox plugin

An XrmToolBox plugin to add or remove Dataverse security roles on **teams** or **users** in bulk. It is made for
**modernized business units**, where a team or user can hold roles from any business unit, and also works with
classic business units.

- **Pick a role on the left, then tick the teams and users on the right** that should have it. Untick to take it away.
  The arrow at the end of a row turns it around: one team or user on the right, and all its roles to tick on the left.
- One sentence at the top always says what will happen, and how many people get or lose something.
- Nothing is written before **Review changes**. It reads what everybody holds at that moment, then shows every change per
  team and user, what stays, and the environment. Changes that somebody else has made meanwhile are never undone.
- Ctrl or Shift picks several at once. **Same roles as...** gives a team or user the roles of another one.
- The environment is always shown at the top. There is a red band above the toolbar if you marked the connection in
  XrmToolBox with a text such as "Prod" or "Production".
- **Stop after this change** ends a long run early. If all went well, one line says so. Otherwise the result opens:
  failed, not known, not tried, done. What failed or was not tried stays as a change to review. **Show result** opens the
  last result again.
- Search, filter by business unit, click a column header to sort. Everything works with the keyboard: Ctrl+K finds any
  role, team or user, F6 moves between the lists, Space ticks, Ctrl+Enter reviews, F5 loads.
- **Impersonating** another user in XrmToolBox empties the lists like a switched connection, and also stops a running
  change, because the rest would be sent as that user. The environment is then shown as "... as (user)".
- **Ignore agent teams**, on by default, leaves out teams whose description contains "power virtual agents". A change takes
  effect with the next **Load / Refresh**.

There is **no undo**.

## Roadmap

- [x] Bulk assign/remove roles on teams
- [x] Bulk assign/remove roles on users
- [x] Plugin tile icon
- [x] First verified build
- [x] Smoke test against a dev org
- [x] Hand a selected team/user to the "Modernized BU Security Role Inspector" tool
- [x] Take over the roles of a team/user from that tool, to give them to somebody else
- [x] Live XrmToolBox smoke test of the two-tool handoff

## Business units

The mode is read from the environment and shown in the toolbar.

- **Modernized:** every business unit's copy of a role is a row of its own, with the business unit beside the name. A tick
  gives exactly that copy. The teams and users of the same business unit are listed first. If Dataverse refuses a role, you
  get an error, never another copy.
- **Classic:** a role always comes from the own business unit, so each role is one row. Taking a role away removes every
  copy of it.
- **Could not be read:** that takes enough privileges. You see every copy, as above. Only if Dataverse refuses a new role and
  gives the business unit as the reason, the copy of the own business unit is given instead, and the result says so.

A role that comes from another business unit than before is given first and then taken away from the old one. If it can't be
given, the old one stays.

**Same roles as** gives the copy of the own business unit for each role that the other one has from its own. Roles from a
third business unit stay as they are.

Both lists can be filtered by business unit, and the roles also by solution. A solution holds a role once, so all copies of
it are listed.

Good to know:

- If the solutions can't be read, that filter is left out and the tool says so.
- Access teams can't hold security roles, so they are not listed.
- Disabled users can get a role. The review and the result say so.
- **Load / Refresh** keeps your changes, unless the environment has another business unit mode now. Switching the connection
  clears them.
- If the answer to a change gets lost, the roles are read again. If that doesn't settle it, the result says that it is not
  known whether it was saved.
- Loading reads all role assignments and team memberships. If the memberships can't be read, the head counts are left out.
- Your own privileges apply. To give or take roles you need `prvAssignRole`.

## Install

Published on [NuGet.org](https://www.nuget.org/packages/BuMatrixSecurityRoleAssigner) as
`BuMatrixSecurityRoleAssigner`. The easiest way to get it is straight from XrmToolBox: open
**Tool Library**, search for **"Modernized BU Security Role Assigner"**, and install — no manual
DLL copying needed. To build and deploy from source instead, see Build/Deploy below.

## Build

Requires Visual Studio 2022 (or `dotnet` SDK) with the **.NET Framework 4.8** targeting pack
and the **.NET desktop development** workload.

```
dotnet restore
dotnet build -c Release
```

Output: `BuMatrixSecurityRoleAssigner\bin\Release\BuMatrixSecurityRoleAssigner.dll` (plus
`BuMatrixSecurityRoleAssigner.Core.dll`, which it depends on).

> If your XrmToolBox build still runs on .NET Framework 4.6.2, change `<TargetFramework>`
> in both `.csproj` files to `net462`.

## Deploy (from a source build)

Copy `BuMatrixSecurityRoleAssigner.dll` **and** `BuMatrixSecurityRoleAssigner.Core.dll` into
the XrmToolBox plugins folder:

```
%AppData%\MscrmTools\XrmToolBox\Plugins
```

Don't copy the SDK / XrmToolBox assemblies from `bin` — the host already ships those, and
copying them can cause version conflicts. Restart XrmToolBox; the plugin appears as
**Modernized BU Security Role Assigner**.

## Use

1. Open the plugin and connect to an environment.
2. Click **Load / Refresh** (or press F5).
3. Pick a role on the left, or several with Ctrl or Shift.
4. Tick the teams on the right that should have it, or switch to **Users** above the list.
5. Click **Review changes**, check the list and confirm.

To see and change everything that one team or user has, click the arrow at the end of its row, or find it with Ctrl+K.

### Inspect a team or user

Turn to one team or user, then click **Inspect** to open it in the companion tool
[Modernized BU Security Role Inspector](https://github.com/martintoelk/User-Team-Role-Inspector-with-Matrix-BU),
which lists every role that team or user holds, directly and, for a user, through teams.

XrmToolBox does the switching: it opens the Inspector if it isn't already open, on the same connection, and says so
itself if the tool isn't installed. Then install it from the Tool Library.

### Give somebody the roles of someone else

In the Role Inspector, select a user or team and click **Give the direct roles to others**. This tool then opens with
their roles picked; for a user, those assigned directly. Nothing else is decided: you tick who gets them and review as
always. Changes that you have not saved yet stay.

This needs the versions of both tools that are named "Modernized BU ...". While only one of them is updated:

- This tool still opens an older Inspector, which is called "User/Team Role Inspector".
- An older version of this tool can't find the renamed Inspector. Update this tool first.

## Files

| File | Purpose |
|------|---------|
| `BuMatrixSecurityRoleAssigner.Core/TeamRoleAssignmentService.cs` | Add/remove logic + team/user/role data access, depends only on `IOrganizationService` |
| `BuMatrixSecurityRoleAssigner.Core/RoleData.cs`, `Sheet.cs`, `ToolSession.cs` | What is loaded; the changes and the question on top of it; what may run |
| `BuMatrixSecurityRoleAssigner.Core/ChangePlan.cs`, `AssignmentPlan.cs`, `AssignmentRun.cs` | What a review shows, and carrying it out |
| `BuMatrixSecurityRoleAssigner.Core/MirrorModel.cs`, `MirrorRules.cs`, `MirrorWords.cs` | The Mirror screen without the screen: ticks, rows, sentence. Shared design, change it there |
| `BuMatrixSecurityRoleAssigner.Core/Models.cs` | `TeamItem`, `UserItem`, `RoleItem`, `OperationLog`, `IAssignmentTarget` |
| `BuMatrixSecurityRoleAssigner.Core/RoleHandoff.cs` | Wire format for what this tool and the Role Inspector send each other |
| `BuMatrixSecurityRoleAssigner.Core/BuMatrixSecurityRoleAssigner.Core.csproj` | Class library (net48), no WinForms/XTB dependency |
| `BuMatrixSecurityRoleAssigner/Plugin.cs` | XrmToolBox export/metadata (the plugin factory) |
| `BuMatrixSecurityRoleAssigner/BuMatrixSecurityRoleAssignerControl.cs` | UI wiring, threading (`WorkAsync`), calls into Core |
| `BuMatrixSecurityRoleAssigner/BuMatrixSecurityRoleAssignerControl.Designer.cs` | WinForms UI |
| `BuMatrixSecurityRoleAssigner/OtherTool.cs` | Under which name the Role Inspector is installed |
| `BuMatrixSecurityRoleAssigner/MessageDialog.cs`, `StopBar.cs` | Question and result dialog; the bar with the stop button |
| `BuMatrixSecurityRoleAssigner/MirrorView.cs`, `MirrorLists.cs`, `MirrorFinder.cs`, `Look.cs` | The Mirror screen, drawn. Shared design, change it there |
| `BuMatrixSecurityRoleAssigner/BuMatrixSecurityRoleAssigner.csproj` | SDK-style project (net48, WinForms), references Core |

## License

[MIT](LICENSE)
