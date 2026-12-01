using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace StoreX.Tests;

public class ModuleBoundaryTests
{
    private static readonly Regex ModuleInternalReferenceRegex = new(
        @"StoreX\.Api\.Modules\.(?<module>[A-Za-z]\w*)\.(Application|Configurations|Domain|Endpoints|Entities|Seeding)(\.|$)",
        RegexOptions.Compiled);


    // Exact temporary exceptions for modules that still use the central DbContext.
    private static readonly (string Path, string ClassName)[] AllowedDbContextUsers =
    [
        ("Organization/Application/BranchService.cs", "BranchService"),
        ("Accounting/Application/AccountService.cs", "AccountService"),
        ("Accounting/Application/AccountingPeriodService.cs", "AccountingPeriodService"),
        ("Accounting/Application/PostingService.cs", "PostingService"),
        ("Accounting/Seeding/AccountingSeeder.cs", "AccountingSeeder"),
        ("Accounting/Application/PartyLedgerQuery.cs", "PartyLedgerQuery"),
        ("Accounting/Application/AccountBalanceQuery.cs", "AccountBalanceQuery"),
        ("Accounting/Application/AccountingReportService.cs", "AccountingReportService"),
        ("Parties/Application/PartyService.cs", "PartyService"),
        ("Parties/Application/PartyLookup.cs", "PartyLookup"),
        ("Parties/Seeding/PartiesSeeder.cs", "PartiesSeeder"),
        ("Treasury/Application/CashboxService.cs", "CashboxService"),
        ("Treasury/Application/BankAccountService.cs", "BankAccountService"),
        ("Treasury/Application/TreasuryDocumentChecks.cs", "TreasuryDocumentChecks"),
        ("Treasury/Application/ReceiptService.cs", "ReceiptService"),
        ("Treasury/Application/ReceiptPostingService.cs", "ReceiptPostingService"),
        ("Treasury/Application/PaymentService.cs", "PaymentService"),
        ("Treasury/Application/PaymentPostingService.cs", "PaymentPostingService"),
        ("Treasury/Application/CashTransferService.cs", "CashTransferService"),
        ("Treasury/Application/CashTransferPostingService.cs", "CashTransferPostingService"),
        ("Treasury/Application/TreasuryBalanceQuery.cs", "TreasuryBalanceQuery"),
        ("Treasury/Seeding/TreasurySeeder.cs", "TreasurySeeder")
    ];

    [Fact]
    public void Modules_ShouldNotDependOnOtherModulesInternals()
    {
        var modulesDirectory = GetModulesDirectory();
        var moduleDirectories = Directory.GetDirectories(modulesDirectory);
        var violations = new List<string>();

        foreach (var moduleDirectory in moduleDirectories)
        {
            var currentModule = Path.GetFileName(moduleDirectory);

            foreach (var sourceFile in Directory.GetFiles(
                         moduleDirectory,
                         "*.cs",
                         SearchOption.AllDirectories))
            {
                var syntaxTree = CSharpSyntaxTree.ParseText(
                    File.ReadAllText(sourceFile));

                var root = syntaxTree.GetRoot();

                var referencedNames = root.DescendantNodes()
                    .OfType<NameSyntax>()
                    .Select(name => name.ToString())
                    .Select(name => name.Replace("global::", string.Empty));

                foreach (var referencedName in referencedNames)
                {
                    var match = ModuleInternalReferenceRegex.Match(
                        referencedName);

                    if (!match.Success)
                        continue;

                    var referencedModule =
                        match.Groups["module"].Value;

                    if (!moduleDirectories.Any(directory =>
                            string.Equals(
                                Path.GetFileName(directory),
                                referencedModule,
                                StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    if (string.Equals(
                            currentModule,
                            referencedModule,
                            StringComparison.Ordinal))
                    {
                        continue;
                    }

                    violations.Add(
                        $"{currentModule} depends on internal code of " +
                        $"{referencedModule}: " +
                        Path.GetRelativePath(modulesDirectory, sourceFile));
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            "Module boundary violations were found:" +
            Environment.NewLine +
            string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Modules_ShouldNotAccessCentralDbContextDirectly()
    {
        var modulesDirectory = GetModulesDirectory();
        var violations = new List<string>();

        foreach (var sourceFile in Directory.GetFiles(
                     modulesDirectory,
                     "*.cs",
                     SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(
                modulesDirectory,
                sourceFile);

            var currentModule = relativePath
                .Split(Path.DirectorySeparatorChar)[0];

            var syntaxTree = CSharpSyntaxTree.ParseText(
                File.ReadAllText(sourceFile));

            var root = syntaxTree.GetRoot();

            foreach (var usingDirective in root.DescendantNodes()
                         .OfType<UsingDirectiveSyntax>())
            {
                var namespaceName = usingDirective.Name?
                    .ToString()
                    .Replace("global::", string.Empty);

                const string dbContextNamespace =
                    "StoreX.Api.Infrastructure.Persistence";

                if (namespaceName is null ||
                    !(namespaceName.Equals(
                          dbContextNamespace,
                          StringComparison.Ordinal) ||
                      namespaceName.StartsWith(
                          dbContextNamespace + ".",
                          StringComparison.Ordinal)))
                {
                    continue;
                }

                var normalizedPath = relativePath.Replace('\\', '/');
                var isAllowedUsing =
                    AllowedDbContextUsers.Any(allowed =>
                        string.Equals(allowed.Path, normalizedPath, StringComparison.OrdinalIgnoreCase)) ||
                    (string.Equals(currentModule, "Catalog", StringComparison.Ordinal) &&
                     (normalizedPath.StartsWith("Catalog/Application/", StringComparison.Ordinal) ||
                      normalizedPath.StartsWith("Catalog/Seeding/", StringComparison.Ordinal)));

                if (!isAllowedUsing)
                    violations.Add(relativePath);
            }

            foreach (var identifier in root.DescendantNodes()
                         .OfType<IdentifierNameSyntax>()
                         .Where(node =>
                             node.Identifier.ValueText == "StoreXDbContext"))
            {
                var containingClass = identifier
                    .Ancestors()
                    .OfType<ClassDeclarationSyntax>()
                    .FirstOrDefault();

                var normalizedRefPath = relativePath.Replace(Path.DirectorySeparatorChar, '/');
                var isAllowedReference =
                    AllowedDbContextUsers.Any(allowed =>
                        string.Equals(allowed.Path, normalizedRefPath, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(allowed.ClassName, containingClass?.Identifier.ValueText, StringComparison.Ordinal)) ||
                    (string.Equals(currentModule, "Catalog", StringComparison.Ordinal) &&
                     (normalizedRefPath.StartsWith("Catalog/Application/", StringComparison.Ordinal) ||
                      normalizedRefPath.StartsWith("Catalog/Seeding/", StringComparison.Ordinal)));

                if (!isAllowedReference)
                    violations.Add(relativePath);
            }
        }

        Assert.True(
            violations.Count == 0,
            "Modules must not access StoreXDbContext directly. " +
            "Use module contracts instead." +
            Environment.NewLine +
            string.Join(Environment.NewLine, violations.Distinct()));
    }

    [Fact]
    public void Organization_ShouldNotDependOnIdentityModule()
    {
        var modulesDirectory = GetModulesDirectory();
        var organizationDirectory = Path.Combine(modulesDirectory, "Organization");
        var violations = new List<string>();

        foreach (var sourceFile in Directory.GetFiles(
                     organizationDirectory,
                     "*.cs",
                     SearchOption.AllDirectories))
        {
            var syntaxTree = CSharpSyntaxTree.ParseText(
                File.ReadAllText(sourceFile));
            var root = syntaxTree.GetRoot();

            foreach (var usingDirective in root.DescendantNodes()
                         .OfType<UsingDirectiveSyntax>())
            {
                var namespaceName = usingDirective.Name?
                    .ToString()
                    .Replace("global::", string.Empty);

                if (namespaceName is not null &&
                    (namespaceName.Equals(
                         "StoreX.Api.Modules.Identity",
                         StringComparison.Ordinal) ||
                     namespaceName.StartsWith(
                         "StoreX.Api.Modules.Identity.",
                         StringComparison.Ordinal)))
                {
                    violations.Add(
                        $"{Path.GetRelativePath(organizationDirectory, sourceFile)} -> {namespaceName}");
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            "Organization must not depend on Identity. Shared contracts belong in Shared:" +
            Environment.NewLine +
            string.Join(Environment.NewLine, violations));
    }

    private static string GetModulesDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName,
                "src",
                "StoreX.Api",
                "Modules");

            if (Directory.Exists(candidate))
                return candidate;

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            "Could not locate the StoreX modules directory.");
    }
}
