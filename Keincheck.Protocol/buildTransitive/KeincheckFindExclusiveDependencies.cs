// Source of the KeincheckFindExclusiveDependencies MSBuild task.
//
// KeincheckEnabled.targets compiles this file with RoslynCodeTaskFactory, and only in a build that
// has Keincheck switched off, so a build with it on never pays for the compile. It ships as source
// inside the package rather than as a task assembly: there is nothing to version separately, and
// no assembly for Visual Studio's long-lived MSBuild nodes to hold locked across package upgrades.
//
// What it answers: which restored packages exist ONLY because of Keincheck. Those are the Keincheck
// packages themselves plus everything that is reachable from the project's own dependencies only
// by passing through one of them: the MCP SDK and the Microsoft.Extensions packages it pulls in,
// unless something else in the app needs them too. It also names the shared frameworks (ASP.NET
// Core, for the embedded Keincheck package) that only those packages asked for.
//
// It reads obj/project.assets.json because nothing else carries that information. The SDK's items
// say which package each FILE came from, but not which package depends on which, nor which package
// asked for a framework; @(TransitiveFrameworkReference) is a bare list of names.
//
// The rule is deliberately conservative in the one direction that matters. A package is kept if
// ANY non-Keincheck path reaches it, in ANY target framework or runtime of the restore, so a wrong
// answer can only leave something in, never take out a dependency the app still uses.
//
// The file must compile against netstandard2.0 with the compiler's default language version, under
// both the .NET and the .NET Framework (Visual Studio) MSBuild, so it uses no newer API or syntax
// and does its own JSON parsing: no JSON library is reliably referenceable from an inline task on
// both. KEINCHECK_TASK_TESTS compiles just the graph logic, without MSBuild, for the unit tests.

#if KEINCHECK_TASK_TESTS
#nullable disable
#endif

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

#if !KEINCHECK_TASK_TESTS
using System.IO;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

public sealed class KeincheckFindExclusiveDependencies : Task
{
    /// <summary>$(ProjectAssetsFile): the restore output, obj/project.assets.json.</summary>
    [Required]
    public string ProjectAssetsFile { get; set; }

    /// <summary>
    /// @(FrameworkReference). A framework the project references itself (an item without
    /// IsTransitiveFrameworkReference=true) is never reported, whoever else asked for it.
    /// </summary>
    public ITaskItem[] FrameworkReferences { get; set; }

    /// <summary>Packages to remove; each carries NuGetPackageId, for MatchOnMetadata.</summary>
    [Output]
    public ITaskItem[] ExcludedPackages { get; set; }

    /// <summary>Transitive framework references to remove.</summary>
    [Output]
    public ITaskItem[] ExcludedFrameworks { get; set; }

    public override bool Execute()
    {
        var direct = new List<string>();
        if (FrameworkReferences != null)
        {
            foreach (var item in FrameworkReferences)
            {
                if (!string.Equals(item.GetMetadata("IsTransitiveFrameworkReference"), "true", StringComparison.OrdinalIgnoreCase))
                    direct.Add(item.ItemSpec);
            }
        }

        KeincheckDependencyGraph.Result result;
        try
        {
            result = KeincheckDependencyGraph.Analyze(File.ReadAllText(ProjectAssetsFile), direct);
        }
        catch (Exception e)
        {
            // Refuse rather than guess. Carrying on would either ship Keincheck in a build that
            // asked not to have it, or strip something the app needs.
            Log.LogError(
                "Keincheck is disabled for this build (KeincheckEnabled=false) but could not work out which packages to remove from it, because '{0}' could not be read: {1} Restore the project again, or build with -p:KeincheckEnabled=true.",
                ProjectAssetsFile, e.Message);
            return false;
        }

        var packages = new List<ITaskItem>();
        foreach (var name in result.ExcludedPackages)
        {
            var item = new TaskItem(name);
            item.SetMetadata("NuGetPackageId", name);
            packages.Add(item);
        }

        var frameworks = new List<ITaskItem>();
        foreach (var name in result.ExcludedFrameworks)
            frameworks.Add(new TaskItem(name));

        ExcludedPackages = packages.ToArray();
        ExcludedFrameworks = frameworks.ToArray();

        Log.LogMessage(MessageImportance.Normal,
            "Keincheck: disabled for this build; removing packages: {0}.",
            string.Join(", ", result.ExcludedPackages));
        if (result.ExcludedFrameworks.Count > 0)
        {
            Log.LogMessage(MessageImportance.Normal,
                "Keincheck: disabled for this build; removing framework references: {0}.",
                string.Join(", ", result.ExcludedFrameworks));
        }

        return true;
    }
}
#endif

public static class KeincheckDependencyGraph
{
    public sealed class Result
    {
        public List<string> ExcludedPackages = new List<string>();
        public List<string> ExcludedFrameworks = new List<string>();
    }

    private sealed class Library
    {
        public string Name;
        public bool IsPackage;
        public readonly HashSet<string> Dependencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> Frameworks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A package published by this repository: Keincheck, or Keincheck.anything.</summary>
    public static bool IsKeincheckPackage(string name)
    {
        return string.Equals(name, "Keincheck", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Keincheck.", StringComparison.OrdinalIgnoreCase);
    }

    public static Result Analyze(string assetsJson, IEnumerable<string> directFrameworkReferences)
    {
        var root = AsObject(new JsonReader(assetsJson).ReadDocument(), "the document");

        // Every library of every target, merged by name. Merging the targets (each target
        // framework, with and without a runtime identifier) is what makes the answer conservative:
        // an edge present in any of them keeps its package.
        var libraries = new Dictionary<string, Library>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in AsObject(Get(root, "targets"), "targets").Values)
        {
            foreach (var entry in AsObject(target, "a target"))
            {
                // Keys are "Name/Version".
                int slash = entry.Key.IndexOf('/');
                string name = slash < 0 ? entry.Key : entry.Key.Substring(0, slash);
                var body = AsObject(entry.Value, entry.Key);

                Library library;
                if (!libraries.TryGetValue(name, out library))
                {
                    library = new Library { Name = name };
                    libraries.Add(name, library);
                }

                library.IsPackage |= string.Equals(Get(body, "type") as string, "package", StringComparison.OrdinalIgnoreCase);

                var dependencies = Get(body, "dependencies") as Dictionary<string, object>;
                if (dependencies != null)
                    library.Dependencies.UnionWith(dependencies.Keys);

                var frameworks = Get(body, "frameworkReferences") as List<object>;
                if (frameworks != null)
                {
                    foreach (var framework in frameworks)
                    {
                        var frameworkName = framework as string;
                        if (!string.IsNullOrEmpty(frameworkName))
                            library.Frameworks.Add(frameworkName);
                    }
                }
            }
        }

        // The project's own dependencies, packages and project references alike, from every
        // framework. Entries read "Name >= 1.2.3".
        var roots = new List<string>();
        foreach (var group in AsObject(Get(root, "projectFileDependencyGroups"), "projectFileDependencyGroups").Values)
        {
            foreach (var dependency in AsArray(group, "a dependency group"))
            {
                var text = (dependency as string ?? string.Empty).Trim();
                int space = text.IndexOf(' ');
                string name = space < 0 ? text : text.Substring(0, space);
                if (name.Length > 0)
                    roots.Add(name);
            }
        }

        // Everything reachable without passing through a Keincheck package stays.
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        foreach (var name in roots)
            Visit(name, libraries, keep, pending);
        while (pending.Count > 0)
        {
            Library library;
            if (libraries.TryGetValue(pending.Pop(), out library))
            {
                foreach (var dependency in library.Dependencies)
                    Visit(dependency, libraries, keep, pending);
            }
        }

        var result = new Result();
        var neededFrameworks = new HashSet<string>(directFrameworkReferences ?? new string[0], StringComparer.OrdinalIgnoreCase);
        var candidateFrameworks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var library in libraries.Values)
        {
            // Only packages are ever removed. A project library is the app's own code, and is
            // reachable without Keincheck anyway: no package can depend on a project.
            if (keep.Contains(library.Name) || !library.IsPackage)
            {
                neededFrameworks.UnionWith(library.Frameworks);
                continue;
            }

            result.ExcludedPackages.Add(library.Name);
            candidateFrameworks.UnionWith(library.Frameworks);
        }

        foreach (var framework in candidateFrameworks)
        {
            if (!neededFrameworks.Contains(framework))
                result.ExcludedFrameworks.Add(framework);
        }

        result.ExcludedPackages.Sort(StringComparer.OrdinalIgnoreCase);
        result.ExcludedFrameworks.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    private static void Visit(string name, Dictionary<string, Library> libraries, HashSet<string> keep, Stack<string> pending)
    {
        Library library;
        bool known = libraries.TryGetValue(name, out library);
        if (known && library.IsPackage && IsKeincheckPackage(library.Name))
            return;
        if (keep.Add(known ? library.Name : name))
            pending.Push(name);
    }

    private static object Get(Dictionary<string, object> obj, string key)
    {
        object value;
        return obj.TryGetValue(key, out value) ? value : null;
    }

    private static Dictionary<string, object> AsObject(object value, string what)
    {
        var obj = value as Dictionary<string, object>;
        if (obj == null)
            throw new FormatException("expected an object for " + what + ".");
        return obj;
    }

    private static List<object> AsArray(object value, string what)
    {
        var array = value as List<object>;
        if (array == null)
            throw new FormatException("expected an array for " + what + ".");
        return array;
    }

    /// <summary>
    /// Just enough JSON for project.assets.json: objects become Dictionary&lt;string, object&gt;,
    /// arrays List&lt;object&gt;, strings string, and numbers, true, false and null their raw text.
    /// </summary>
    private sealed class JsonReader
    {
        private readonly string _text;
        private int _position;

        public JsonReader(string text)
        {
            _text = text;
        }

        public object ReadDocument()
        {
            var value = ReadValue();
            SkipWhitespace();
            if (_position != _text.Length)
                throw Error("unexpected content after the document");
            return value;
        }

        private object ReadValue()
        {
            SkipWhitespace();
            if (_position >= _text.Length)
                throw Error("unexpected end of the document");

            switch (_text[_position])
            {
                case '{': return ReadObject();
                case '[': return ReadArray();
                case '"': return ReadString();
                default: return ReadLiteral();
            }
        }

        private Dictionary<string, object> ReadObject()
        {
            var obj = new Dictionary<string, object>(StringComparer.Ordinal);
            _position++;
            SkipWhitespace();
            if (Peek() == '}')
            {
                _position++;
                return obj;
            }

            while (true)
            {
                SkipWhitespace();
                if (Peek() != '"')
                    throw Error("expected a property name");
                var key = ReadString();
                SkipWhitespace();
                Expect(':');
                obj[key] = ReadValue();
                SkipWhitespace();
                if (Peek() == ',')
                {
                    _position++;
                    continue;
                }
                Expect('}');
                return obj;
            }
        }

        private List<object> ReadArray()
        {
            var array = new List<object>();
            _position++;
            SkipWhitespace();
            if (Peek() == ']')
            {
                _position++;
                return array;
            }

            while (true)
            {
                array.Add(ReadValue());
                SkipWhitespace();
                if (Peek() == ',')
                {
                    _position++;
                    continue;
                }
                Expect(']');
                return array;
            }
        }

        private string ReadString()
        {
            Expect('"');
            var builder = new StringBuilder();
            while (true)
            {
                if (_position >= _text.Length)
                    throw Error("unterminated string");
                char c = _text[_position++];
                if (c == '"')
                    return builder.ToString();
                if (c != '\\')
                {
                    builder.Append(c);
                    continue;
                }

                if (_position >= _text.Length)
                    throw Error("unterminated escape");
                char escape = _text[_position++];
                switch (escape)
                {
                    case 'b': builder.Append('\b'); break;
                    case 'f': builder.Append('\f'); break;
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'u':
                        if (_position + 4 > _text.Length)
                            throw Error("truncated unicode escape");
                        builder.Append((char)int.Parse(_text.Substring(_position, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        _position += 4;
                        break;
                    default: builder.Append(escape); break; // " \ /
                }
            }
        }

        private string ReadLiteral()
        {
            int start = _position;
            while (_position < _text.Length && ",:]} \t\r\n".IndexOf(_text[_position]) < 0)
                _position++;
            if (_position == start)
                throw Error("expected a value");
            return _text.Substring(start, _position - start);
        }

        private void SkipWhitespace()
        {
            while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
                _position++;
        }

        private char Peek()
        {
            if (_position >= _text.Length)
                throw Error("unexpected end of the document");
            return _text[_position];
        }

        private void Expect(char c)
        {
            if (Peek() != c)
                throw Error("expected '" + c + "'");
            _position++;
        }

        private FormatException Error(string message)
        {
            return new FormatException(message + " at offset " + _position.ToString(CultureInfo.InvariantCulture) + ".");
        }
    }
}
