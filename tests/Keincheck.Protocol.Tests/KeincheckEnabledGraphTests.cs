using Xunit;

namespace Keincheck.Protocol.Tests;

/// <summary>
/// The decision behind the KeincheckEnabled switch: which restored packages, and which shared
/// frameworks, a build with Keincheck off may remove.
/// </summary>
/// <remarks>
/// The logic ships as source in Keincheck.Protocol's buildTransitive folder and is compiled into
/// the consuming build by RoslynCodeTaskFactory; this project compiles the same file (see the
/// csproj). Getting it wrong in one direction ships Keincheck in a Release build; in the other it
/// strips a dependency the app still uses, and the app fails at runtime. Both are pinned here, on
/// hand-written restore outputs shaped like obj/project.assets.json.
/// </remarks>
public class KeincheckEnabledGraphTests
{
    // An Avalonia app: Avalonia directly, Keincheck.Avalonia directly. Avalonia is also a
    // dependency of Keincheck.Avalonia, the MCP SDK sits behind Keincheck.Core.
    private const string AvaloniaApp = """
        {
          "version": 3,
          "targets": {
            "net10.0": {
              "Avalonia/12.0.4": { "type": "package", "dependencies": { "MicroCom.Runtime": "0.11.4" } },
              "MicroCom.Runtime/0.11.4": { "type": "package" },
              "Keincheck.Avalonia/1.0.0": { "type": "package", "dependencies": { "Avalonia": "12.0.4", "Keincheck.Client": "1.0.0", "Keincheck.Core": "1.0.0" } },
              "Keincheck.Client/1.0.0": { "type": "package", "dependencies": { "Keincheck.Core": "1.0.0", "Keincheck.Protocol": "1.0.0", "Microsoft.Extensions.DependencyInjection": "8.0.1" } },
              "Keincheck.Core/1.0.0": { "type": "package", "dependencies": { "Keincheck.Protocol": "1.0.0", "ModelContextProtocol": "1.4.0" } },
              "Keincheck.Protocol/1.0.0": { "type": "package", "build": { "buildTransitive/Keincheck.Protocol.targets": {} } },
              "Microsoft.Extensions.DependencyInjection/8.0.1": { "type": "package", "dependencies": { "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.7" } },
              "Microsoft.Extensions.DependencyInjection.Abstractions/10.0.7": { "type": "package" },
              "ModelContextProtocol/1.4.0": { "type": "package", "dependencies": { "ModelContextProtocol.Core": "1.4.0" } },
              "ModelContextProtocol.Core/1.4.0": { "type": "package", "dependencies": { "Microsoft.Extensions.Logging.Abstractions": "10.0.7" } },
              "Microsoft.Extensions.Logging.Abstractions/10.0.7": { "type": "package", "dependencies": { "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.7" } }
            }
          },
          "projectFileDependencyGroups": {
            "net10.0": [ "Avalonia >= 12.0.4", "Keincheck.Avalonia >= 1.0.0" ]
          }
        }
        """;

    private static KeincheckDependencyGraph.Result Analyze(string json, params string[] directFrameworks)
        => KeincheckDependencyGraph.Analyze(json, directFrameworks);

    [Fact]
    public void Removes_Keincheck_And_Everything_Only_It_Brought_In()
    {
        var result = Analyze(AvaloniaApp);

        Assert.Equal(
            new[]
            {
                "Keincheck.Avalonia", "Keincheck.Client", "Keincheck.Core", "Keincheck.Protocol",
                "Microsoft.Extensions.DependencyInjection", "Microsoft.Extensions.DependencyInjection.Abstractions",
                "Microsoft.Extensions.Logging.Abstractions", "ModelContextProtocol", "ModelContextProtocol.Core",
            },
            result.ExcludedPackages);
        Assert.Empty(result.ExcludedFrameworks);
    }

    [Fact]
    public void Keeps_A_Dependency_The_App_Also_Reaches_Another_Way_And_Everything_Below_It()
    {
        // The app uses logging itself. That keeps Logging.Abstractions, and through it the
        // DependencyInjection.Abstractions it depends on, even though Keincheck reaches both too.
        var json = AvaloniaApp.Replace(
            "\"Keincheck.Avalonia >= 1.0.0\" ]",
            "\"Keincheck.Avalonia >= 1.0.0\", \"Microsoft.Extensions.Logging.Abstractions >= 10.0.0\" ]");

        var result = Analyze(json);

        Assert.DoesNotContain("Microsoft.Extensions.Logging.Abstractions", result.ExcludedPackages);
        Assert.DoesNotContain("Microsoft.Extensions.DependencyInjection.Abstractions", result.ExcludedPackages);
        Assert.Contains("Microsoft.Extensions.DependencyInjection", result.ExcludedPackages);
        Assert.Contains("ModelContextProtocol.Core", result.ExcludedPackages);
    }

    [Fact]
    public void Never_Keeps_A_Keincheck_Package_However_It_Is_Reached()
    {
        // Through one of the app's own projects, and directly, at once.
        const string json = """
            {
              "targets": {
                "net10.0": {
                  "UiLib/1.0.0": { "type": "project", "dependencies": { "Keincheck.Wpf": "1.0.0" } },
                  "Keincheck.Wpf/1.0.0": { "type": "package", "dependencies": { "Keincheck.Protocol": "1.0.0" } },
                  "Keincheck.Protocol/1.0.0": { "type": "package" }
                }
              },
              "projectFileDependencyGroups": { "net10.0": [ "UiLib >= 1.0.0", "Keincheck.Protocol >= 1.0.0" ] }
            }
            """;

        var result = Analyze(json);

        Assert.Equal(new[] { "Keincheck.Protocol", "Keincheck.Wpf" }, result.ExcludedPackages);
    }

    [Fact]
    public void Never_Removes_A_Project()
    {
        const string json = """
            {
              "targets": {
                "net10.0": {
                  "UiLib/1.0.0": { "type": "project", "dependencies": { "Keincheck.Client": "1.0.0" } },
                  "Keincheck.Client/1.0.0": { "type": "package" }
                }
              },
              "projectFileDependencyGroups": { "net10.0": [ "Keincheck.Client >= 1.0.0" ] }
            }
            """;

        Assert.Equal(new[] { "Keincheck.Client" }, Analyze(json).ExcludedPackages);
    }

    [Fact]
    public void Removes_A_Framework_Only_Removed_Packages_Asked_For()
    {
        const string json = """
            {
              "targets": {
                "net10.0": {
                  "Keincheck/1.0.0": { "type": "package", "dependencies": { "ModelContextProtocol.AspNetCore": "1.4.0" }, "frameworkReferences": [ "Microsoft.AspNetCore.App" ] },
                  "ModelContextProtocol.AspNetCore/1.4.0": { "type": "package", "frameworkReferences": [ "Microsoft.AspNetCore.App" ] }
                }
              },
              "projectFileDependencyGroups": { "net10.0": [ "Keincheck >= 1.0.0" ] }
            }
            """;

        Assert.Equal(new[] { "Microsoft.AspNetCore.App" }, Analyze(json).ExcludedFrameworks);
    }

    [Fact]
    public void Keeps_A_Framework_A_Kept_Library_Or_The_Project_Itself_Needs()
    {
        const string withWebProject = """
            {
              "targets": {
                "net10.0": {
                  "Keincheck/1.0.0": { "type": "package", "frameworkReferences": [ "Microsoft.AspNetCore.App" ] },
                  "WebLib/1.0.0": { "type": "project", "frameworkReferences": [ "Microsoft.AspNetCore.App" ] }
                }
              },
              "projectFileDependencyGroups": { "net10.0": [ "Keincheck >= 1.0.0", "WebLib >= 1.0.0" ] }
            }
            """;
        Assert.Empty(Analyze(withWebProject).ExcludedFrameworks);

        var embeddedOnly = withWebProject.Replace(", \"WebLib >= 1.0.0\"", "").Replace(
            "\"WebLib/1.0.0\": { \"type\": \"project\", \"frameworkReferences\": [ \"Microsoft.AspNetCore.App\" ] }",
            "\"Other/1.0.0\": { \"type\": \"package\" }");
        Assert.Equal(new[] { "Microsoft.AspNetCore.App" }, Analyze(embeddedOnly).ExcludedFrameworks);
        Assert.Empty(Analyze(embeddedOnly, "Microsoft.AspNetCore.App").ExcludedFrameworks);
    }

    [Fact]
    public void An_Edge_In_Any_Target_Keeps_Its_Package()
    {
        // Only the runtime-specific graph has the app's package depending on the shared one.
        const string json = """
            {
              "targets": {
                "net10.0": {
                  "AppPackage/1.0.0": { "type": "package" },
                  "Keincheck.Client/1.0.0": { "type": "package", "dependencies": { "Shared": "1.0.0" } },
                  "Shared/1.0.0": { "type": "package" }
                },
                "net10.0/win-x64": {
                  "AppPackage/1.0.0": { "type": "package", "dependencies": { "Shared": "1.0.0" } },
                  "Keincheck.Client/1.0.0": { "type": "package", "dependencies": { "Shared": "1.0.0" } },
                  "Shared/1.0.0": { "type": "package" }
                }
              },
              "projectFileDependencyGroups": { "net10.0": [ "AppPackage >= 1.0.0", "Keincheck.Client >= 1.0.0" ] }
            }
            """;

        Assert.Equal(new[] { "Keincheck.Client" }, Analyze(json).ExcludedPackages);
    }

    [Fact]
    public void Matches_Dependency_Names_Regardless_Of_Case()
    {
        // A nuspec may spell a dependency's id in another case than the package that satisfies it.
        const string json = """
            {
              "targets": {
                "net10.0": {
                  "AppPackage/1.0.0": { "type": "package", "dependencies": { "shared.thing": "1.0.0" } },
                  "Keincheck.Client/1.0.0": { "type": "package", "dependencies": { "SHARED.THING": "1.0.0" } },
                  "Shared.Thing/1.0.0": { "type": "package" }
                }
              },
              "projectFileDependencyGroups": { "net10.0": [ "appPackage >= 1.0.0", "keincheck.client >= 1.0.0" ] }
            }
            """;

        Assert.Equal(new[] { "Keincheck.Client" }, Analyze(json).ExcludedPackages);
    }

    [Theory]
    [InlineData("keincheck", true)]
    [InlineData("Keincheck.Avalonia", true)]
    [InlineData("KEINCHECK.REMOTE", true)]
    [InlineData("KeincheckExtras", false)]
    [InlineData("My.Keincheck", false)]
    public void Recognises_The_Keincheck_Packages_By_Name(string name, bool expected)
        => Assert.Equal(expected, KeincheckDependencyGraph.IsKeincheckPackage(name));

    [Fact]
    public void Reads_The_Json_The_Restore_Writes()
    {
        // Escapes, numbers, booleans and null all occur in a real assets file.
        const string json = """
            {
              "version": 3,
              "targets": {
                "net10.0": {
                  "Keincheck.Core/1.0.0": { "type": "package", "sha512": "a\/b\u002B==", "serviceable": true, "files": null }
                }
              },
              "projectFileDependencyGroups": { "": [], "net10.0": [ "Keincheck.Core >= 1.0.0" ] },
              "project": { "restore": { "projectPath": "C:\\src\\App\\App.csproj", "warn": false, "retries": 1.5e1 } }
            }
            """;

        Assert.Equal(new[] { "Keincheck.Core" }, Analyze(json).ExcludedPackages);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"targets\": { } ")]
    [InlineData("{ \"targets\": [ ], \"projectFileDependencyGroups\": { } }")]
    [InlineData("{ \"projectFileDependencyGroups\": { } }")]
    [InlineData("{ \"targets\": { }, \"projectFileDependencyGroups\": { } } trailing")]
    public void Refuses_An_Assets_File_It_Cannot_Read(string json)
        => Assert.Throws<FormatException>(() => Analyze(json));
}
