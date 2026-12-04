using Xunit;

namespace Keincheck.Remote.Tests;

/// <summary>
/// Tests that set <c>KEINCHECK_REMOTE</c> or <c>KEINCHECK_REMOTE_FILE</c>. Environment variables
/// are process-wide and xunit runs test classes in parallel, so without this one class's
/// variable would leak into another's resolution midway through it.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessEnvironment
{
    public const string Name = "Process environment";
}
