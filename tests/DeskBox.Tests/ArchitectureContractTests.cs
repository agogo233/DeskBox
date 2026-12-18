using System.Text.RegularExpressions;

namespace DeskBox.Tests;

/// <summary>
/// Architecture boundary guards (pluginization roadmap section 7, stage 1.5).
///
/// Zero-assembly-split posture: feature code stays inside the host project, so
/// the boundary is enforced by ratcheted snapshots instead of compiler
/// assemblies. Three surfaces are frozen per feature:
///   1. the file inventory (additions/renames require a deliberate snapshot
///      update here);
///   2. the set of host namespaces feature sources may use (new host-internal
///      dependencies, including any DeskBox.Views usage, are rejected);
///   3. ambient App.Current.WidgetManager access counts (the planned broker
///      migration may only shrink them).
/// The DeskBox.Abstractions contract assembly gets its own purity guard.
/// Aot smoke/fixture partials, SettingsViewModel partials, host window
/// partials (ContentWidgetWindow/WidgetManager) are excluded: they are
/// host-owned until the roadmap moves them.
/// </summary>
public sealed class ArchitectureContractTests
{
    private static readonly string[] SearchDirectories =
    [
        "src/DeskBox/ViewModels",
        "src/DeskBox/Controls/WidgetContents",
        "src/DeskBox/Controls",
        "src/DeskBox/Views/SettingsSections",
        "src/DeskBox/Views",
        "src/DeskBox/Services",
        "src/DeskBox/Helpers",
        "src/DeskBox/Models",
    ];

    private static readonly string[] HostNamespaceAllowList =
    [
        "DeskBox.Contracts",
        "DeskBox.Controls",
        "DeskBox.Controls.Search",
        "DeskBox.Controls.Studio",
        "DeskBox.Controls.Todo",
        "DeskBox.Controls.WidgetContents",
        "DeskBox.Helpers",
        "DeskBox.Models",
        "DeskBox.Platform",
        "DeskBox.Services",
        "DeskBox.Services.Audio",
        "DeskBox.Services.CustomWidgetCapabilities",
        "DeskBox.Services.DragDrop",
        "DeskBox.Services.Lyrics",
        "DeskBox.Services.Media",
        "DeskBox.Services.Performance",
        "DeskBox.ViewModels",
    ];

    private sealed record FeatureSpec(
        string Name,
        string[] NameTokens,
        string[] NameTokenExclusions,
        string[] ExtraFiles);

    private static readonly FeatureSpec[] Features =
    [
        new("Weather", ["Weather", "CitySearch"], [], []),
        new("Todo", ["Todo"], [], []),
        new("Music", ["Music"], [], []),
        new("Glance", ["Glance"], [],
        [
            "src/DeskBox/Services/LocalCalendarPresentationSource.cs",
            "src/DeskBox/Services/SystemFontCatalogService.cs",
        ]),
        new("Search", ["Search"], ["CitySearch"], []),
        new("QuickCapture", ["QuickCapture"], [], []),
    ];

    private static readonly Dictionary<string, int> FrozenFeatureFileCounts =
        new(StringComparer.Ordinal)
        {
            // Local fork re-baseline after the 1.6.2 merge: the upstream
            // desktop Search widget and split popup partials add seven Search
            // files, while the local QuickCapture surface extensions were
            // retired during the earlier merge.
            // 1.6.3 merge: upstream weather places/skins/forecast partials
            // add four Weather feature files (places flyout, widget content
            // splits, provider reconciliation).
            ["Weather"] = 23,
            // 1.6.3 merge: upstream todo scheduling (natural-date recognition,
            // quick-schedule dropdowns, export workflow, overdue bar) adds
            // thirteen Todo feature files.
            ["Todo"] = 63,
            // 1.6.3 merge: upstream glance instance migration and store
            // reconciliation add three Glance feature files.
            ["Glance"] = 33,
            // 1.6.3 merge: upstream music inline-volume guards, compositor
            // pressure monitor and lyrics/pointer guard partials add seven
            // Music feature files.
            ["Music"] = 32,
            // 1.6.3 merge: upstream search category editing, remote search
            // connection, everything indexing and session memory add twelve
            // Search feature files.
            ["Search"] = 51,
            // 1.6.3 merge: upstream quick-capture drag package, material
            // brush cache and surface reorder partials add two files.
            ["QuickCapture"] = 33,
        };

    private static readonly Dictionary<string, int> FrozenAmbientWidgetManagerAccess =
        new(StringComparer.Ordinal)
        {
            ["src/DeskBox/Controls/WidgetContents/QuickCaptureSurfaceContent.BatchAndExport.cs"] = 3,
            ["src/DeskBox/Controls/WidgetContents/TodoWidgetContent.Export.cs"] = 1,
            ["src/DeskBox/Controls/WidgetContents/TodoWidgetContent.Menus.cs"] = 1,
            ["src/DeskBox/ViewModels/QuickCaptureWidgetViewModel.Operations.cs"] = 1,
            ["src/DeskBox/Views/SearchPopupWindow.xaml.cs"] = 4,
        };

    // Feature files that still declare inside a DeskBox.Views* namespace. They
    // predate the boundary guard and are re-homed by roadmap stage 2 (settings
    // sections become feature-owned UserControls). The SearchPopupWindow and
    // QuickCapture popout partial families plus the upstream Todo export
    // partial stay host-view-coupled after the 1.6.0 merge (partial classes
    // must share the host namespace).
    private static readonly string[] GrandfatheredHostViewNamespaceFiles =
    [
        "src/DeskBox/Views/SettingsSections/GlanceWidgetSettingsSection.xaml.cs",
        "src/DeskBox/Views/SettingsSections/SearchSettingsSection.xaml.cs",
        "src/DeskBox/Views/SearchPopupWindow.xaml.cs",
        "src/DeskBox/Views/SearchPopupWindow.CategoryTabs.cs",
        "src/DeskBox/Views/SearchPopupWindow.CommandPalette.cs",
        "src/DeskBox/Views/SearchPopupWindow.OutboundDrag.cs",
        "src/DeskBox/Views/SearchPopupWindow.WindowInteraction.cs",
        "src/DeskBox/Views/SearchPopupWindow.ResultsAndPreview.cs",
        "src/DeskBox/Views/QuickCapturePopoutWindow.xaml.cs",
        "src/DeskBox/Views/QuickCaptureWindowCoordinator.cs",
        "src/DeskBox/Controls/WidgetContents/TodoWidgetContent.Export.cs",
        "src/DeskBox/Controls/WidgetContents/TodoWidgetContent.DetailNotesAndSteps.cs",
        "src/DeskBox/Controls/WidgetContents/TodoWidgetContent.EditingAndUndo.cs",
        "src/DeskBox/Controls/WidgetContents/TodoWidgetContent.ListInteraction.cs",
        "src/DeskBox/Controls/WidgetContents/TodoWidgetContent.Menus.cs",
        "src/DeskBox/Controls/WidgetContents/TodoWidgetContent.xaml.cs",
        "src/DeskBox/Controls/WidgetContents/QuickCaptureSurfaceContent.InlineComposer.cs",
        "src/DeskBox/Controls/WidgetContents/QuickCaptureSurfaceContent.PasteAndZoom.cs",
        "src/DeskBox/Controls/WidgetContents/QuickCaptureSurfaceContent.xaml.cs",
        "src/DeskBox/Controls/WidgetContents/SearchWidgetContent.xaml.cs",
        "src/DeskBox/Controls/Todo/TodoQuickAddBar.xaml.cs",
        // Upstream 1.6.3: standalone search command-palette helper colocated
        // with the popup window family; same stage-2 re-homing track.
        "src/DeskBox/Views/SearchCommandPalette.cs",
        // Upstream 1.6.3: search popup file-menu partial; shares the host
        // SearchPopupWindow partial family above.
        "src/DeskBox/Views/SearchPopupWindow.FileMenu.cs",
        // Upstream 1.6.3: result-view menu and resume partials, same
        // SearchPopupWindow family.
        "src/DeskBox/Views/SearchPopupWindow.ResultViewMenu.cs",
        "src/DeskBox/Views/SearchPopupWindow.Resume.cs",
        // Upstream 1.6.3: music inline-volume guard activates the host window
        // base directly; rides the same stage-2 re-homing track.
        "src/DeskBox/Controls/WidgetContents/MusicWidgetContent.LyricsAndPointerGuards.cs",
    ];

        // Subdirectories of the search directories that are themselves registered
        // search directories (their files are already enumerated and deduped).
        // Any other subdirectory containing .cs files trips the directory-tree test.
        private static readonly Dictionary<string, string[]> RegisteredSubdirectories =
            new(StringComparer.Ordinal)
            {
                ["src/DeskBox/Views"] = ["SettingsSections", "Dialogs"],
                // Local fork: Search/Studio/Todo controls are first-class feature
                // control trees (search popup extras, agent studio, todo content).
                ["src/DeskBox/Controls"] = ["WidgetContents", "Search", "Studio", "Todo"],
                // Upstream 1.6.3: todo scheduling helpers (natural-date parser,
                // quick-schedule vocabulary) live under their own folder.
                ["src/DeskBox/Helpers"] = ["TodoScheduling"],
            // Plugin pipeline host-side code (B1); runtime-agnostic package
            // machinery, deliberately outside the six-feature inventory.
            // Local fork: the remaining service families live in feature
            // subdirectories (AI monitor, custom widgets, sync stores, ...).
            ["src/DeskBox/Services"] =
            [
                "Plugins",
                "Ai",
                "AiMonitor",
                "Appearance",
                "Audio",
                "Backup",
                "Clipboard",
                "CustomWidgetCapabilities",
                "CustomWidgetRuntime",
                "CustomWidgets",
                "DesktopOrganization",
                "Diagnostics",
                "Distribution",
                "Display",
                "DragDrop",
                "FileDisplay",
                "Glance",
                "Ipc",
                "Lyrics",
                "Media",
                "Navigation",
                "Performance",
                "Search",
                "Shell",
                "ShellIntegration",
                "Startup",
                "Storage",
                "Studio",
                "UIAccess",
                "Updates",
                "WidgetGroups",
            ],
        };

    [Fact]
    public void FeatureFileInventory_MatchesFrozenCounts()
    {
        foreach (FeatureSpec feature in Features)
        {
            string[] files = EnumerateFeatureFiles(feature).Order().ToArray();
            int expected = FrozenFeatureFileCounts[feature.Name];
            Assert.True(
                files.Length == expected,
                $"{feature.Name}: expected {expected} feature source files, found {files.Length}. " +
                "If this change is intentional, update FrozenFeatureFileCounts deliberately. Files:\n" +
                string.Join('\n', files));
        }
    }

    [Fact]
    public void FeatureSources_StayWithinFrozenHostNamespaceSet()
    {
        foreach (FeatureSpec feature in Features)
        {
            foreach (string file in EnumerateFeatureFiles(feature))
            {
                // Grandfathered settings/window files live inside DeskBox.Views
                // and may reference their own host view namespace without
                // tripping the host-coupling guard; stage 2 re-homes them into
                // feature-owned controls (see GrandfatheredHostViewNamespaceFiles).
                bool grandfathered = GrandfatheredHostViewNamespaceFiles.Contains(
                    RepositoryRelative(file), StringComparer.Ordinal);
                string selfFeatureNamespace = $"DeskBox.Features.{feature.Name}";

                foreach (string usingDirective in ExtractDeskBoxUsings(file))
                {
                    if (grandfathered &&
                        (usingDirective.StartsWith("DeskBox.Views.", StringComparison.Ordinal) ||
                         string.Equals(usingDirective, "DeskBox.Views", StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    Assert.True(
                        HostNamespaceAllowList.Contains(usingDirective, StringComparer.Ordinal) ||
                        string.Equals(
                            usingDirective,
                            selfFeatureNamespace,
                            StringComparison.Ordinal),
                        $"{file}: feature code may not depend on host namespace '{usingDirective}'. " +
                        "Feature sources must stay within " + string.Join(", ", HostNamespaceAllowList) +
                        " (DeskBox.Views is host-owned; new host namespaces require a roadmap decision " +
                        "and a deliberate allow-list update).");
                }
            }
        }
    }

    [Fact]
    public void FeatureSources_DoNotUseRootUsingStaticAliasOrFullyQualifiedHostReferences()
    {
        foreach (FeatureSpec feature in Features)
        {
            foreach (string file in EnumerateFeatureFiles(feature))
            {
                int lineNumber = 0;
                foreach (string line in File.ReadLines(file))
                {
                    lineNumber++;
                    string trimmed = line.TrimStart();

                    if (trimmed.StartsWith("//", StringComparison.Ordinal) ||
                        trimmed.StartsWith("*", StringComparison.Ordinal) ||
                        trimmed.StartsWith("namespace ", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (trimmed.StartsWith("using ", StringComparison.Ordinal))
                    {
                        // Strip trailing comments before matching the directive so
                        // "using DeskBox; // rationale" cannot slip past the checks.
                        string statement = trimmed;
                        int commentIndex = statement.IndexOf("//", StringComparison.Ordinal);
                        if (commentIndex >= 0)
                        {
                            statement = statement[..commentIndex].TrimEnd();
                        }

                        Assert.False(
                            Regex.IsMatch(statement, @"^using\s+DeskBox\s*;$", RegexOptions.IgnoreCase),
                            $"{file}:{lineNumber}: 'using DeskBox;' is not allowed in feature code; it " +
                            "imports the host root namespace (App and friends) without tripping the " +
                            "using allow list.");
                        Assert.False(
                            Regex.IsMatch(statement, @"^using\s+static\s+DeskBox\.", RegexOptions.IgnoreCase),
                            $"{file}:{lineNumber}: 'using static DeskBox.*' is not allowed in feature code.");
                        Assert.False(
                            Regex.IsMatch(
                                statement,
                                @"^using\s+(?:static\s+)?[A-Za-z_][A-Za-z0-9_]*\s*=\s*(?:global\s*::\s*)?DeskBox\s*\.",
                                RegexOptions.IgnoreCase),
                            $"{file}:{lineNumber}: namespace aliases for DeskBox.* are not allowed in " +
                            "feature code.");

                        // Deliberately no continue: using lines must also pass the
                        // fully-qualified token checks below ("using global::DeskBox.Views;"
                        // and "using DeskBox.Views;" are caught by the token scan).
                    }

                    Assert.False(
                        trimmed.Contains("global::DeskBox.", StringComparison.Ordinal),
                        $"{file}:{lineNumber}: global::DeskBox.* references bypass the using allow list.");

                    // Grandfathered settings/window files legitimately touch
                    // host view types (e.g. SearchSettingsSection hosts
                    // HotkeyRecorderDialog); they are already registered for
                    // re-homing by stage 2, so their DeskBox.Views references
                    // are not new host couplings.
                    if (!GrandfatheredHostViewNamespaceFiles.Contains(
                            RepositoryRelative(file), StringComparer.Ordinal))
                    {
                        Assert.False(
                            trimmed.Contains("DeskBox.Views.", StringComparison.Ordinal) ||
                            trimmed.Contains("DeskBox.Views;", StringComparison.Ordinal),
                            $"{file}:{lineNumber}: fully-qualified DeskBox.Views references bypass the " +
                            "using allow list; move the dependency behind a contract instead.");
                    }
                }
            }
        }
    }

    [Fact]
    public void GrandfatheredHostViewNamespaceList_MustShrinkToZeroByStageTwo()
    {
        Assert.Equal(26, GrandfatheredHostViewNamespaceFiles.Length);
    }

    [Fact]
    public void FeatureSources_DeclareOnlyFeatureOrContractNamespaces()
    {
        foreach (FeatureSpec feature in Features)
        {
            foreach (string file in EnumerateFeatureFiles(feature))
            {
                string relative = RepositoryRelative(file);
                if (GrandfatheredHostViewNamespaceFiles.Contains(relative, StringComparer.Ordinal))
                {
                    continue;
                }

                string? declaredNamespace = ExtractNamespaceDeclaration(file);
                Assert.NotNull(declaredNamespace);
                Assert.False(
                    declaredNamespace.StartsWith("DeskBox.Views", StringComparison.Ordinal),
                    $"{file}: feature code declares '{declaredNamespace}'. Declaring inside a host " +
                    "namespace makes host types visible without using directives, bypassing the " +
                    "allow list. Re-home the file (see roadmap stage 2).");
            }
        }
    }

    [Fact]
    public void FeatureSearchDirectories_HaveNoUnregisteredSubdirectories()
    {
        foreach (string directory in SearchDirectories)
        {
            string directoryPath = TestPaths.FromRepository(directory);
            if (!Directory.Exists(directoryPath))
            {
                continue;
            }

            string[] registered = RegisteredSubdirectories.GetValueOrDefault(directory, []);
            string[] unregisteredSubdirectoryFiles = Directory
                .EnumerateFiles(directoryPath, "*.cs", SearchOption.AllDirectories)
                .Where(path =>
                {
                    string relative = Path.GetRelativePath(directoryPath, path)
                        .Replace(Path.DirectorySeparatorChar, '/');
                    if (relative.StartsWith("bin/", StringComparison.OrdinalIgnoreCase) ||
                        relative.StartsWith("obj/", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }

                    string? subdirectory = Path.GetDirectoryName(relative);
                    return !string.IsNullOrEmpty(subdirectory) &&
                           !registered.Contains(
                               subdirectory.Replace(Path.DirectorySeparatorChar, '/'),
                               StringComparer.Ordinal);
                })
                .ToArray();

            Assert.True(
                unregisteredSubdirectoryFiles.Length == 0,
                $"{directory}: unregistered subdirectories contain source files:\n" +
                string.Join('\n', unregisteredSubdirectoryFiles) +
                "\nRegister the subdirectory in ArchitectureContractTests or move the files; " +
                "unregistered trees are invisible to the feature boundary guards.");
        }
    }

    [Fact]
    public void FeatureSources_AmbientWidgetManagerAccessStaysAtFrozenCounts()
    {
        var actual = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (FeatureSpec feature in Features)
        {
            foreach (string file in EnumerateFeatureFiles(feature))
            {
                int count = CountOccurrences(file, "App.Current.WidgetManager") +
                            CountOccurrences(file, "App.Current?.WidgetManager");
                if (count > 0)
                {
                    actual[RepositoryRelative(file)] = count;
                }
            }
        }

        Assert.Equal(
            FrozenAmbientWidgetManagerAccess.Keys.Order(),
            actual.Keys.Order());
        foreach ((string file, int expected) in FrozenAmbientWidgetManagerAccess)
        {
            Assert.Equal(expected, actual[file]);
        }
    }

    [Fact]
    public void AbstractionsAssembly_StaysWithinContractNamespaces()
    {
        string[] allowedPrefixes =
        [
            "System",
            "Microsoft",
            "WinRT",
            "DeskBox.Models",
            "DeskBox.Contracts",
            "DeskBox.Services",
        ];

        string root = TestPaths.FromRepository("src/DeskBox.Abstractions");
        foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            foreach (string usingDirective in ExtractDeskBoxUsings(file))
            {
                Assert.True(
                    allowedPrefixes.Contains(usingDirective, StringComparer.Ordinal),
                    $"{file}: the Abstractions contract assembly may not depend on '{usingDirective}'. " +
                    "Host namespaces would make the contract assembly circular.");
            }
        }
    }

    private static IEnumerable<string> EnumerateFeatureFiles(FeatureSpec feature)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string directory in SearchDirectories)
        {
            string directoryPath = TestPaths.FromRepository(directory);
            if (!Directory.Exists(directoryPath))
            {
                continue;
            }

            // Recursive so future feature subdirectories stay under boundary
            // guards; the HashSet dedupes directories that are nested inside
            // other registered directories (Views/SettingsSections, Controls/
            // WidgetContents).
            foreach (string path in Directory.EnumerateFiles(
                         directoryPath,
                         "*.cs",
                         SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(directoryPath, path)
                    .Replace(Path.DirectorySeparatorChar, '/');
                if (relative.StartsWith("bin/", StringComparison.OrdinalIgnoreCase) ||
                    relative.StartsWith("obj/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string fileName = Path.GetFileName(path);
                if (IsExcludedFileName(fileName))
                {
                    continue;
                }

                bool matches = feature.NameTokens.Any(token =>
                    fileName.Contains(token, StringComparison.Ordinal));
                bool excluded = feature.NameTokenExclusions.Any(token =>
                    fileName.Contains(token, StringComparison.Ordinal));
                if (matches && !excluded)
                {
                    files.Add(Path.GetFullPath(path));
                }
            }
        }

        foreach (string file in files)
        {
            yield return file;
        }

        foreach (string extra in feature.ExtraFiles)
        {
            string path = TestPaths.FromRepository(extra);
            Assert.True(File.Exists(path), $"Missing declared feature file: {extra}");
            Assert.True(
                !files.Contains(Path.GetFullPath(path), StringComparer.OrdinalIgnoreCase),
                $"{extra} is both a glob match and an ExtraFiles entry; remove one of the two.");
            yield return path;
        }
    }

    private static string? ExtractNamespaceDeclaration(string file)
    {
        foreach (string line in File.ReadLines(file))
        {
            string trimmed = line.TrimStart();
            if (trimmed.StartsWith("namespace ", StringComparison.Ordinal))
            {
                string declaration = trimmed["namespace ".Length..].Trim();
                int terminator = declaration.IndexOfAny([';', '{']);
                return terminator > 0 ? declaration[..terminator].Trim() : declaration;
            }
        }

        return null;
    }

    private static bool IsExcludedFileName(string fileName) =>
        (fileName.Contains(".Aot", StringComparison.Ordinal) &&
            fileName.EndsWith("Smoke.cs", StringComparison.Ordinal)) ||
        fileName.StartsWith("Aot", StringComparison.Ordinal) &&
            fileName.EndsWith("Fixture.cs", StringComparison.Ordinal) ||
        fileName.StartsWith("SettingsViewModel.", StringComparison.Ordinal) ||
        fileName.StartsWith("ContentWidgetWindow.", StringComparison.Ordinal) ||
        fileName.StartsWith("WidgetManager.", StringComparison.Ordinal);

    private static IEnumerable<string> ExtractDeskBoxUsings(string file)
    {
        foreach (string line in File.ReadLines(file))
        {
            string trimmed = line.TrimStart();
            if (!trimmed.StartsWith("using ", StringComparison.Ordinal))
            {
                continue;
            }

            // Space-tolerant ("using DeskBox .Views;"), global::-prefixed and
            // static-import forms are all normalized to canonical dotted names
            // so the allow list cannot be bypassed by token separation alone.
            Match match = Regex.Match(
                trimmed,
                @"^using\s+(?:static\s+)?(?:global\s*::\s*)?(DeskBox(?:\s*\.\s*[A-Za-z_][A-Za-z0-9_]*)+)\s*;",
                RegexOptions.IgnoreCase);
            if (match.Success)
            {
                string canonical = Regex.Replace(match.Groups[1].Value, @"\s*", string.Empty);
                yield return canonical;
            }
        }
    }

    private static int CountOccurrences(string file, string token)
    {
        int count = 0;
        int index = 0;
        string content = File.ReadAllText(file);
        while ((index = content.IndexOf(token, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += token.Length;
        }

        return count;
    }

    private static string RepositoryRelative(string path) =>
        Path.GetRelativePath(TestPaths.FromRepository("."), path)
            .Replace(Path.DirectorySeparatorChar, '/');
}
