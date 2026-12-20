# Interactive screen qualification

The explicit cases in [screen capture](WindowsScreenCaptureSourceTests.cs) and
[system inventory](WindowsSystemInventorySourceTests.cs) need an active,
unlocked Windows desktop with an attached monitor. They open a test window and
can capture real desktop pixels. Close or hide private content before running
them. Do not run them in a locked, disconnected, or displayless session.

From the repository root, build the restored project and run only those explicit
cases with the [xUnit in-process runner](../Audio/README.md#normal-deterministic-checks):

```powershell
dotnet build .\tests\Kora.Windows.IntegrationTests\Kora.Windows.IntegrationTests.csproj --configuration Release --runtime win-x64 --no-restore
$runner = '.\tests\Kora.Windows.IntegrationTests\bin\Release\net11.0-windows10.0.19041.0\win-x64\Kora.Windows.IntegrationTests.exe'
& $runner -explicit only `
    -class Kora.Windows.IntegrationTests.Screen.WindowsScreenCaptureSourceTests `
    -class Kora.Windows.IntegrationTests.Screen.WindowsSystemInventorySourceTests
```

Qualification requires all seven rows to pass. A missing-monitor skip or a
`NotExecuted` result is not qualification evidence. The
[ordinary Windows integration run](../../../CONTRIBUTING.md#development-checks)
still requires the cancellation, process inventory, and service inventory cases
to pass.
