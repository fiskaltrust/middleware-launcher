# Command line behaviour tests

These tests pin down **what the launcher does with a command line**: which command runs, which
configuration properties end up set, and which command lines are refused. They exist so the behaviour
before and after the System.CommandLine update (`2.0.0-beta4` → `2.0.2`) can be compared.

```csharp
[Fact]
public async Task Flag_without_a_value_is_true()
{
    var result = await _launcher.InvokeAsync("run", "--sandbox");

    result.ShouldHaveRun("run");
    result.ConfiguredProperties.Should().Equal(new Dictionary<string, string> { ["sandbox"] = "true" });
}
```

## Layout

| File | Role |
| --- | --- |
| `*CommandTests.cs` | The tests. Version independent, one file per command (`RootCommandTests` covers the tree as a whole). |
| `LauncherInvocation.cs` | Result of one invocation, plus the `ShouldHaveRun` / `ShouldBeRejected` assertions. Version independent. |
| `Backend/LauncherCli.cs` | **The only version dependent file.** Backend for System.CommandLine 2.0.x. |
| `Backend/LauncherCli.beta4.cs.txt` | The same backend for 2.0.0-beta4. Not compiled (`.txt`). |

The backend builds the same command tree as `Program.cs`, but instead of running the real handlers it records
which command was reached and which options were bound. It never starts the launcher.

The contract is `new LauncherCli().InvokeAsync(params string[] args)` returning a `LauncherInvocation`. A backend for
another version only has to fill that record.

A test is either `ShouldHaveRun("<command>")` (accepted, handler reached) or `ShouldBeRejected()` (no handler ran,
non-zero exit code, and no unhandled exception). Tests that cover strictness have "rejected" in their name.

## Running

Current version:

```sh
dotnet test test/fiskaltrust.Launcher.UnitTest --filter "FullyQualifiedName~Cli"
```

Previous version (beta4), from the repository root:

```sh
git worktree add ../launcher-beta4 f3fa44f^
cp -R test/fiskaltrust.Launcher.UnitTest/Cli ../launcher-beta4/test/fiskaltrust.Launcher.UnitTest/Cli
cp test/fiskaltrust.Launcher.UnitTest/Cli/Backend/LauncherCli.beta4.cs.txt ../launcher-beta4/test/fiskaltrust.Launcher.UnitTest/Cli/Backend/LauncherCli.cs
```

then in `../launcher-beta4/test/fiskaltrust.Launcher.UnitTest/fiskaltrust.Launcher.UnitTest.csproj`:

* add package references `System.CommandLine` and `System.CommandLine.NamingConventionBinder` (`2.0.0-beta4.22272.1`)
  and `Microsoft.Extensions.Logging.Abstractions`
* if the older test files do not compile there, exclude them, e.g.
  `<Compile Remove="Configuration/**;Constants/**;Cryption/**;Helpers/**" />`

```sh
dotnet test ../launcher-beta4/test/fiskaltrust.Launcher.UnitTest --filter "FullyQualifiedName~Cli"
```

Use `--filter "FullyQualifiedName~Cli&FullyQualifiedName!~rejected"` to look at binding only, without strictness.

## Known differences between beta4 and 2.0.x

All other tests pass on both versions.

| Difference | beta4 | 2.0.x |
| --- | --- | --- |
| Unknown options, unexpected arguments, unknown commands, options of another command, wrong case | Silently ignored, the handler ran | Parse error, handler does not run (`doctor` stays lenient on purpose) |
| Invalid or missing option values (`--cashbox-id not-a-guid`, `--download-retry many`, …) | Unhandled exception while binding | Parse error |
| Repeated single value option (`--access-token a --access-token b`) | Unhandled exception while binding | Parse error |
| `config` without `set` / `get` | Exit code 0, nothing happens | Rejected |
| Configuration file options after `config set` / `config get` | Ignored | Rejected (they belong before `set` / `get`) |
| `--launcher-port` | Accepted | Removed, rejected |
| `--processhost-ping-period-sec` | Declared as string, the value never reached the configuration | `int`, the value is applied |
| Parse error text | None | Printed to the output |

## Caveats

* The backend duplicates the wiring of `Program.cs`. If `Program.cs` changes how commands are added, update the backend as well.
* The tests observe the options that were bound, not what the handlers then do with them.
