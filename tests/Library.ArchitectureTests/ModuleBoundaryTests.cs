using System.Reflection;

namespace Library.ArchitectureTests;

/// <summary>
/// Guards the modular-monolith rules, so a shortcut that couples two modules fails the build in CI.
/// </summary>
public sealed class ModuleBoundaryTests
{
    private static readonly string[] Modules = ["Staff", "Members", "Catalog", "Circulation", "Acquisitions"];

    public static TheoryData<string> ModuleNames => new(Modules);

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Module_depends_only_on_the_contracts_of_other_modules(string module)
    {
        var forbidden = Modules.Where(m => m != module).Select(m => $"Library.Modules.{m}").ToHashSet();

        var violations = ReferencedAssemblies($"Library.Modules.{module}").Where(forbidden.Contains).ToList();

        Assert.Empty(violations);
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Contracts_do_not_depend_on_any_module(string module)
    {
        var contracts = $"Library.Modules.{module}.Contracts";
        if (!AssemblyExists(contracts))
            return; // e.g. Circulation exposes no contracts yet

        var violations = ReferencedAssemblies(contracts).Where(name => name.StartsWith("Library.Modules.", StringComparison.Ordinal)).ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Shared_kernel_does_not_depend_on_any_module()
    {
        var violations = ReferencedAssemblies("Library.Shared").Where(name => name.StartsWith("Library.Modules.", StringComparison.Ordinal)).ToList();

        Assert.Empty(violations);
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Module_exposes_only_its_registration_class(string module)
    {
        var publicTypes = Assembly.Load($"Library.Modules.{module}").GetExportedTypes()
            .Where(t => t.Namespace?.EndsWith(".Migrations", StringComparison.Ordinal) != true) // EF generates these as public
            .Select(t => t.Name)
            .ToList();

        Assert.Equal([$"{module}Module"], publicTypes);
    }

    private static IEnumerable<string> ReferencedAssemblies(string assemblyName)
        => Assembly.Load(assemblyName).GetReferencedAssemblies().Select(a => a.Name!);

    private static bool AssemblyExists(string assemblyName)
    {
        try
        {
            Assembly.Load(assemblyName);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }
}
