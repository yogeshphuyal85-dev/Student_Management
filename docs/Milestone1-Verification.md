# Milestone 1 verification · 31 December 2026

## Environment

Windows x64 build 26300, SDK 11.0.101 (10.0.405 also installed), MAUI Windows 11.0.0, Android 37.2.31, iOS and Mac Catalyst 27.2.11039, Node 24.18.0. The existing project has no solution file. The Windows target is net11.0-windows10.0.19041.0. See [report notes](Milestone1-Report-Notes.md) for resolved application and test library versions.

## Reproduction

Run PowerShell from the repository root. Allow the Debug app to open and close twice without interacting with the automated test. The smoke test uses Node's built-in WebSocket client and WebView2's temporary debugging endpoint for this test process only.

```powershell
dotnet restore Coursework/Coursework.csproj
if ($LASTEXITCODE -ne 0) {exit $LASTEXITCODE}
dotnet restore Coursework.Tests/Coursework.Tests.csproj
if ($LASTEXITCODE -ne 0) {exit $LASTEXITCODE}
dotnet build Coursework/Coursework.csproj -f net11.0-windows10.0.19041.0 --no-restore
if ($LASTEXITCODE -ne 0) {exit $LASTEXITCODE}
dotnet test Coursework.Tests/Coursework.Tests.csproj --no-restore
if ($LASTEXITCODE -ne 0) {exit $LASTEXITCODE}
node Coursework.Tests/DesktopSmoke.mjs
```

The xUnit project links the application data sources and embedded SQL. Each test creates a new directory and deletes its own temporary files. The desktop script checks a new GUID-named test database exists before filling any form. Temporary WebView profiles and the synthetic desktop database remain under the Windows temporary directory after execution. The script generates secrets in memory. Do not use real accounts for demonstrations.

## Results

| Layer and case | Expected | Observed | Status |
| --- | --- | --- | --- |
| Existing Windows baseline | Build before edits | 0 warnings, 0 errors | Pass |
| Final restore and Debug build | Both restore and desktop compiles | Both up to date, 0 warnings, 0 errors | Pass |
| xUnit suite | All cases execute | 19 passed, 0 failed, 0 skipped, 2 s | Pass |
| Fresh file and reopen | Six tables, version 1, foreign keys on both connections, student retained | All assertions passed, duplicate and orphan rejected | Pass |
| Schema protection | Roll back partial creation, refuse unexpected objects and versions | Failed migration left version 0 and no objects. Nonempty v0, v2, missing index, trigger, column, table and extra table unchanged | Pass |
| Teacher services | No setup on query failure, one account, hashed secrets, throttle, correct session checks | Query failed as expected, duplicate setup denied, fifth failed verification triggered cooldown. Locked and signed-out calls denied | Pass |
| Credential lifecycle | Verify current password, require login after changes, invalidate old password and code | Incorrect credentials denied, replacement code usable once | Pass |
| Registration | Trim values, reject case variants and invalid contacts, reuse groups | Duplicate, invalid group and malformed contacts rejected | Pass |
| Transfer and visibility | A → B → A retains history and one current group, failed move rolls back | Two enrolments, one current, previous name and class preserved on failure. Inactive filter and reactivation passed | Pass |
| Photos | Decode JPEG and PNG, omit BLOB in list, retain on edit, allow removal | Both formats passed. Invalid bytes and oversized input rejected | Pass |
| Subjects and assessments | Scope codes and names, positive credits and marks, restrict removal | Duplicate names and codes within scope rejected. Other class allowed same code. Invalid numbers and restricted deletion rejected | Pass |
| Weight totals | 40% of 80 marks and 60% of 100 marks allowed, 61% rejected | Original weights and maxima persisted. Direct SQL insert and update also rejected by triggers | Pass |
| Desktop setup and access | Setup, acknowledgement and sign-in, gated direct URL and Back | Protected controls stayed hidden before login, while locked and after logout | Pass |
| Desktop student workflow | Add classes and student, preview and transfer, toggle status | Browser file input accepted a synthetic PNG. Preview retained on transfer, replaced and removed. Both status confirmations worked | Pass |
| Desktop subjects | Create subject, add two components, reject 61, edit 59 then 60 | Error displayed, totals changed to 99% then 100%. Removal blocked until confirmed component removals | Pass |
| Desktop security | Change password, reset, reject old recovery code | New code displayed, stale code rejected and login succeeded | Pass |
| Desktop restart | Start signed out, retain student and component totals | Second process required login and displayed DEMO01, Exam and 100% allocation | Pass |
| Repository | Keep local files out of Git | Database sidecars, build output, test results and common credential paths ignored. No tracked database found | Pass |
| Privacy and report comparison | Check original sources | GitHub visibility unverified. No report or draw.io source available | Pending |
| Manual review | Confirm normal path, desktop usability and evidence | No normal-profile launch, native file chooser, keyboard-only walkthrough, visual sizing review or screenshots | Pending |

The desktop run used the actual Windows application and WebView2 DOM actions. Seven groups of UI checks passed in one workflow. Direct navigation used browser history and popstate. File selection used a generated File attached to the input. UI checks do not establish native dialog behaviour or visual quality. Mobile and Mac targets were not built. No screenshots are presented as test results.

## Manual demonstration and screenshot checklist

For an isolated manual walkthrough, use the same PowerShell session for both launches. The profile variable is honoured only by Debug builds. Keep the generated value private and unchanged for the restart.

```powershell
$env:COURSEWORK_TEST_PROFILE = [guid]::NewGuid().ToString('N')
dotnet run --project Coursework/Coursework.csproj -f net11.0-windows10.0.19041.0 --no-build
# Close the window, then run the same command again.
dotnet run --project Coursework/Coursework.csproj -f net11.0-windows10.0.19041.0 --no-build
Remove-Item Env:COURSEWORK_TEST_PROFILE
```

- [ ] Set up a fictional teacher. Store the code offline. Capture the empty sign-in form and Account security page without credentials or recovery codes.
- [ ] Add Computing, semester 1, year 2026, sections A and B. Register Alex Example, DEMO01. Use the native picker with a fictional JPEG or PNG. Capture Students and Student profile after transferring to B.
- [ ] Confirm deactivation, include inactive students and reactivate. Check that cancellation leaves saved values intact.
- [ ] Capture the class-filtered Subjects list with CS1 Applied IT. Add Project out of 80 at 40%, then Exam out of 100 at 60%. Capture Draft, Ready and the rejected 61% edit.
- [ ] Try Tab, Enter, visible focus and narrower windows on all six screens. Lock, try Back, sign in, sign out, close and reopen. Check the profile and allocation again.
- [ ] For the normal path only, launch Windows Machine under the Visual Studio Debug debugger with COURSEWORK_TEST_PROFILE absent. Look for grades.db3 in Output → Debug. The initializer logs the main file from PRAGMA database_list, user_version=1, foreign_keys=1 and six names. Compare the path on restart. Do not enter fictional data here or copy personal paths into the report.
- [ ] Check the GitHub repository visibility badge with authorised account access. Compare the original report and diagrams to the [report notes](Milestone1-Report-Notes.md).
