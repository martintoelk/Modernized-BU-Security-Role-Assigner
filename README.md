# Modernized BU Security Role Assigner — XrmToolBox plugin

An XrmToolBox plugin to bulk-assign or remove Dataverse security **roles** on **teams** or
**users**, built specifically for orgs on the **modernized business units** (matrix
data-access) model. Unlike the classic BU model, where a role can only be associated with a
team/user in its own business unit, modernized BUs let a team or user hold security roles
from **any** business unit. This tool's default behavior takes advantage of that: it assigns
the exact role you selected, keeping its own BU, so you can freely assign roles from a
different BU than the team's or user's.

A legacy classic-BU compatibility path exists for orgs not yet on the modernized model,
auto-detected at run time rather than a manual toggle.

- Left list: every security role, with the **Business Unit** it belongs to.
- Right list: every team (with **Business Unit** and **team type**) or every user (with
  **Business Unit** and **disabled** status). The buttons **Teams** and **Users** above it switch
  between the two. One change never mixes them.
- **Add roles to teams** / **Remove roles from teams** (or users) in the bar at the bottom, plus the
  checkbox **Also remove copies from other business units** (see [Business units](#business-units)).
- That bar says how many rows are checked, how many of them the search hides, and in which environment. It is
  **deep red** when you marked the connection in XrmToolBox with a text such as "Prod" or "Production".
- Before a change, the plugin reads what the checked teams or users have now. The question then
  names the environment and lists every assignment that would really change. **Cancel** is the default.
- **Stop after this change** ends a long run early. What was already sent is finished, and the
  result says what was not tried. Closing the tool stops the run too, but then there is no result.
- After a result is closed, a line below the toolbar still says what happened, where and when.
  **Show result** opens it again, until the next change or load. A change that ends after a switch shows its result once and names its environment.
- **Impersonating** another user in XrmToolBox empties the lists like a switch, and also stops a
  running change, because the rest would be sent as that user. The environment is then shown as
  "... as (user)".
- **Ignore agent teams** checkbox, on by default; on the next refresh it excludes teams whose
  description contains “power virtual agents”.
- Quick text filter above each list.
- Click a column header to sort that list by it; click again to reverse. An arrow marks the
  sorted column, and the sort (and your selection) survives filtering.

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

**Default — modernized business units:** the plugin assigns the **exact role you selected**,
keeping whatever BU it belongs to. This is what you want on orgs with the modern matrix
data-access model, where a team or user can hold roles from any business unit. The BU column
on the role list is there so you pick the right copy.

If Dataverse refuses that role, you get an error, never another copy.

**Classic model:** there's no manual toggle; the mode is read on load and shown above the role
list. The list then has one row per role. Adding assigns the copy in the target's own BU
(matched via `parentrootroleid`), and removing takes away every copy. Targets whose BU has no
copy of the role are skipped and reported.

**Unknown:** the setting can only be read with enough privileges. Without them the plugin tries
the exact role first. Only if Dataverse refuses that role when adding, and gives the business unit
as the reason, it adds the copy in the target's own BU instead and says so in the result.

**Removing roles:** by default, only the exact role/BU pair(s) checked in the role list are
removed. Check **Also remove copies from other business units** to remove every copy of each
checked role that the checked team(s)/user(s) have — useful for cleaning up
after a classic-BU fallback assigned a different-BU copy than the one you'd check today. The
question before the change says how many of them you did not check, and marks them in its list. A copy
from a business unit that was created after loading stays. The question names the targets that may
have one; click **Load / Refresh** to find it.

Either way:
- **Access teams** cannot hold security roles; those teams are reported as errors (the run
  continues for the rest).
- Existing assignments are read before the question and again before the change, so re-running is
  safe — already-assigned pairs are skipped on add, not-assigned pairs are skipped on remove.
- If the answer to a change gets lost, the roles are read again. If that doesn't settle it, the result
  says that it is not known whether it was saved.
- You need the privilege `prvAssignRole` to add or remove roles.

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
3. Optionally clear **Ignore agent teams**, then click **Load / Refresh** to include Power
   Virtual Agent infrastructure teams.
4. Click **Teams** or **Users** above the right list.
5. Check one or more roles (left) and one or more teams/users (right).
6. For removal, optionally check **Also remove copies from other business units** (see [Business units](#business-units)).
7. Click **Add roles to teams** or **Remove roles from teams**.
8. Check the list of changes and confirm.
9. Read the result. What failed or is not known comes first.

### Inspect a team or user

Check a single row on the right, then click **Inspect** above that list, to open it in the companion tool
[Modernized BU Security Role Inspector](https://github.com/martintoelk/User-Team-Role-Inspector-with-Matrix-BU),
which lists every role that team or user holds — directly and, for a user, via team membership.

XrmToolBox does the switching: it opens the Inspector if it isn't already open, on the same
connection, and reports it itself if the tool isn't installed. Install it from the Tool Library
(search "Modernized BU Security Role Inspector") if that happens.

The handoff payload and routing contract are unit-tested and the two-tool flow has passed a live
XrmToolBox smoke test.

### Give somebody the roles of someone else

In the Role Inspector, select a user or team and click **Give the direct roles to others**. This tool then opens with
their roles checked; for a user, those assigned directly. Nothing else is decided: you check who gets them, click
**Add roles** and confirm as always. If rows were checked already, it asks before it replaces them.

This needs the versions of both tools that are named "Modernized BU ...". While only one of them is updated:

- This tool still opens an older Inspector, which is called "User/Team Role Inspector".
- An older version of this tool can't find the renamed Inspector. Update this tool first.

## Files

| File | Purpose |
|------|---------|
| `BuMatrixSecurityRoleAssigner.Core/TeamRoleAssignmentService.cs` | Add/remove logic + team/user/role data access, depends only on `IOrganizationService` |
| `BuMatrixSecurityRoleAssigner.Core/AssignmentPlan.cs`, `AssignmentRun.cs` | What a change would do, shown before it is confirmed, and carrying it out |
| `BuMatrixSecurityRoleAssigner.Core/Models.cs` | `TeamItem`, `UserItem`, `RoleItem`, `OperationLog`, `IAssignmentTarget` |
| `BuMatrixSecurityRoleAssigner.Core/RoleHandoff.cs` | Wire format for what this tool and the Role Inspector send each other |
| `BuMatrixSecurityRoleAssigner.Core/BuMatrixSecurityRoleAssigner.Core.csproj` | Class library (net48), no WinForms/XTB dependency |
| `BuMatrixSecurityRoleAssigner/Plugin.cs` | XrmToolBox export/metadata (the plugin factory) |
| `BuMatrixSecurityRoleAssigner/BuMatrixSecurityRoleAssignerControl.cs` | UI wiring, threading (`WorkAsync`), calls into Core |
| `BuMatrixSecurityRoleAssigner/BuMatrixSecurityRoleAssignerControl.Designer.cs` | WinForms UI |
| `BuMatrixSecurityRoleAssigner/OtherTool.cs` | Under which name the Role Inspector is installed |
| `BuMatrixSecurityRoleAssigner/MessageDialog.cs`, `StopBar.cs` | Question and result dialog; the bar with the stop button |
| `BuMatrixSecurityRoleAssigner/Look.cs` | The look shared by all six role tools |
| `BuMatrixSecurityRoleAssigner/BuMatrixSecurityRoleAssigner.csproj` | SDK-style project (net48, WinForms), references Core |

## License

[MIT](LICENSE)
