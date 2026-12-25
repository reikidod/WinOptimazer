using System.Xml.Linq;
using WinOptimizer.Services;
using Xunit;

namespace WinOptimizer.Tests;

/// <summary>
/// Structural regression tests for the collapsible Fluent UI sections.
/// These tests do not replace visual verification on Windows, but catch accidental
/// removal of the sections or changes to their intended initial state.
/// </summary>
public sealed class UiStructureTests
{
    internal static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "WinOptimizer.csproj")))
            directory = directory.Parent;

        return directory?.FullName
            ?? throw new InvalidOperationException("Не удалось найти корень репозитория.");
    }

    internal static XDocument LoadView(string relativePath) =>
        XDocument.Load(Path.Combine(RepositoryRoot(), relativePath));

    private static IEnumerable<XElement> Elements(XDocument document, string name) =>
        document.Descendants().Where(element => element.Name.LocalName == name);

    private static IEnumerable<XElement> Elements(XElement element, string name) =>
        element.Descendants().Where(child => child.Name.LocalName == name);

    private static string? Attribute(XElement element, string name) =>
        element.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == name)?.Value;

    [Fact]
    public void MainWindowXaml_DoesNotContainEscapedNewlineTextNodes()
    {
        var source = File.ReadAllText(Path.Combine(RepositoryRoot(), "Views/MainWindow.xaml"));
        Assert.DoesNotContain("\\n", source, StringComparison.Ordinal);
    }

    [Fact]
    public void MainShell_UsesGraphiteControlCenterVisualLanguage()
    {
        var view = LoadView("Views/MainWindow.xaml");
        var theme = LoadView("Themes/DarkTheme.xaml");

        Assert.Equal("{DynamicResource BgWindowBrush}", Attribute(view.Root!, "Background"));
        Assert.Contains(Elements(view, "Rectangle"), element =>
            Attribute(element, "Name") == "BackgroundDim" &&
            Attribute(element, "Fill") == "{DynamicResource BgWindowBrush}" &&
            Attribute(element, "Visibility") == "Collapsed");
        Assert.DoesNotContain(Elements(view, "Rectangle"), element =>
            Attribute(element, "Fill") == "{DynamicResource SiteGridBrush}");
        Assert.DoesNotContain(Elements(view, "Ellipse"), element =>
            (string?)element.Attribute("Fill") is "{DynamicResource SiteCyanGlowBrush}" or
                "{DynamicResource SiteBlueGlowBrush}");

        foreach (var (key, value) in new[]
        {
            ("BgWindowColor", "#0B1118"),
            ("BgSidebarColor", "#0B1118"),
            ("BgCardColor", "#131D26"),
            ("AccentColor", "#39DDA7")
        })
        {
            Assert.Contains(Elements(theme, "Color"), element =>
                Attribute(element, "Key") == key && element.Value.Trim() == value);
        }

        var accentButton = Assert.Single(Elements(theme, "Style"), element =>
            Attribute(element, "Key") == "AccentButton");
        Assert.Contains(Elements(accentButton, "Setter"), element =>
            Attribute(element, "Property") == "Background" &&
            Attribute(element, "Value") == "{DynamicResource SiteAccentButtonBrush}");
        Assert.Contains(Elements(accentButton, "Setter"), element =>
            Attribute(element, "Property") == "BorderBrush" &&
            Attribute(element, "Value") == "{DynamicResource SiteAccentButtonBrush}");
    }

    [Fact]
    public void CardSystem_UsesTechnicalPanelGeometry()
    {
        var main = LoadView("Views/MainWindow.xaml");
        var extras = LoadView("Themes/DarkTheme.Extras.xaml");
        var shared = LoadView("Themes/SharedStyles.xaml");
        var dashboardCard = Assert.Single(Elements(main, "Style"), element =>
            Attribute(element, "Key") == "DashboardCard");
        Assert.Contains(Elements(dashboardCard, "Setter"), element =>
            Attribute(element, "Property") == "CornerRadius" &&
            Attribute(element, "Value") == "16");
        Assert.Contains(Elements(dashboardCard, "Setter"), element =>
            Attribute(element, "Property") == "Effect" &&
            Attribute(element, "Value") == "{x:Null}");

        var hoverCard = Assert.Single(Elements(extras, "Style"), element =>
            Attribute(element, "Key") == "HoverCard");
        Assert.Contains(Elements(hoverCard, "Border"), element =>
            Attribute(element, "Name") == "StateRail");

        foreach (var document in new[] { extras, shared })
        {
            var borderCard = Assert.Single(Elements(document, "Style"), element =>
                Attribute(element, "Key") == "BorderCard");
            Assert.Contains(Elements(borderCard, "Setter"), element =>
                Attribute(element, "Property") == "CornerRadius" &&
                Attribute(element, "Value") == "16");
        }
    }

    [Fact]
    public void GamingWizard_ProgressBindingIsOneWayForReadOnlyViewModelProperty()
    {
        var main = LoadView("Views/MainWindow.xaml");
        var gamePage = Assert.Single(Elements(main, "Grid"), element =>
            Attribute(element, "Visibility") == "{Binding IsGamesPage, Converter={StaticResource BoolToVis}}");
        var progress = Assert.Single(Elements(gamePage, "ProgressBar"), element =>
            Attribute(element, "Maximum") == "100");

        Assert.Equal("{Binding Games.WizardProgress, Mode=OneWay}", Attribute(progress, "Value"));
    }

    [Fact]
    public void GameAndUtilityPanels_StayWithinDesignSystemRadius()
    {
        var main = LoadView("Views/MainWindow.xaml");
        var gamePage = Assert.Single(Elements(main, "Grid"), element =>
            Attribute(element, "Visibility") == "{Binding IsGamesPage, Converter={StaticResource BoolToVis}}");

        Assert.DoesNotContain(Elements(gamePage, "Border"), element =>
            double.TryParse(Attribute(element, "CornerRadius"), out var radius) && radius > 16);

        var utilityPages = LoadView("Views/MainWindowPages.xaml");
        Assert.DoesNotContain(Elements(utilityPages, "Border"), element =>
            double.TryParse(Attribute(element, "CornerRadius"), out var radius) && radius > 16);
    }

    [Fact]
    public void DashboardHero_UsesControlCenterStatusPanelInsteadOfDecorativeBanner()
    {
        var view = LoadView("Views/MainWindow.xaml");
        Assert.Contains(Elements(view, "TextBlock"), element =>
            Attribute(element, "Text") == "ELITE");
        Assert.Contains(Elements(view, "TextBlock"), element =>
            Attribute(element, "Text") == "Все инструменты оптимизации Windows");
        Assert.Contains(Elements(view, "Button"), element =>
            Attribute(element, "Content") == "Обновить данные");
    }

    [Fact]
    public void Dashboard_UsesUnifiedTelemetryAndDriveInventoryRows()
    {
        var view = LoadView("Views/MainWindow.xaml");
        Assert.Contains(Elements(view, "Border"), element =>
            Attribute(element, "Name") == "DashboardTelemetryPanel");
        Assert.Contains(Elements(view, "Grid"), element =>
            element.Descendants().Any(child => child.Name.LocalName == "TextBlock" &&
                Attribute(child, "Text") == "{Binding DisplayName}") &&
            element.Descendants().Any(child => child.Name.LocalName == "ProgressBar" &&
                Attribute(child, "Maximum") == "100"));
        Assert.DoesNotContain(Elements(view, "Border"), element =>
            Attribute(element, "Width") == "230" &&
            Attribute(element, "CornerRadius") == "12");
    }

    [Fact]
    public void SharedSurfaces_UseTheNewControlDeskTreatment()
    {
        var shared = LoadView("Themes/SharedStyles.xaml");
        var extras = LoadView("Themes/DarkTheme.Extras.xaml");

        var pageTitle = Assert.Single(Elements(shared, "Style"), element =>
            Attribute(element, "Key") == "PageTitle");
        Assert.Contains(Elements(pageTitle, "Setter"), element =>
            Attribute(element, "Property") == "FontSize" &&
            Attribute(element, "Value") == "27");

        var borderCard = Assert.Single(Elements(shared, "Style"), element =>
            Attribute(element, "Key") == "BorderCard");
        Assert.Contains(Elements(borderCard, "Setter"), element =>
            Attribute(element, "Property") == "CornerRadius" &&
            Attribute(element, "Value") == "16");

        var hoverCard = Assert.Single(Elements(extras, "Style"), element =>
            Attribute(element, "Key") == "HoverCard");
        Assert.Contains(Elements(hoverCard, "Border"), element =>
            Attribute(element, "Name") == "Card" &&
            Attribute(element, "CornerRadius") == "14" &&
            Attribute(element, "BorderThickness") == "1");
    }

    [Fact]
    public void BrandMark_UsesTheSharedApplicationIconResource()
    {
        var document = LoadView("Views/MainWindow.xaml");
        var logoBorders = Elements(document, "Border")
            .Where(element => Attribute(element, "Width") == "38" &&
                Attribute(element, "Height") == "38" &&
                element.Descendants().Any(child => child.Name.LocalName == "Image"))
            .ToArray();
        Assert.NotEmpty(logoBorders);

        var image = Assert.Single(logoBorders[0].Descendants(), element =>
            element.Name.LocalName == "Image");
        Assert.Equal("{StaticResource WinOptimizerAppIcon}", Attribute(image, "Source"));
        Assert.Equal("Uniform", Attribute(image, "Stretch"));

        var app = LoadView("App.xaml");
        Assert.Contains(Elements(app, "BitmapImage"), element =>
            Attribute(element, "Key") == "WinOptimizerAppIcon" &&
            Attribute(element, "UriSource") == "pack://application:,,,/Assets/app-icon-256.png");
    }

    [Fact]
    public void GithubBanner_BrandMarkCoordinatesStayInsideSquare()
    {
        var banner = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs/banner.svg"));
        var document = XDocument.Parse(banner);
        var mark = Assert.Single(document.Descendants(), element =>
            element.Name.LocalName == "g" &&
            (string?)element.Attribute("transform") == "translate(86 94)");
        var paths = mark.Elements().Where(element => element.Name.LocalName == "path").ToList();
        Assert.Equal(2, paths.Count);

        foreach (var path in paths)
        {
            var coordinates = System.Text.RegularExpressions.Regex.Matches(
                (string?)path.Attribute("d") ?? string.Empty,
                @"[-+]?(?:\d+\.?\d*|\.\d+)")
                .Select(match => double.Parse(match.Value, System.Globalization.CultureInfo.InvariantCulture));
            Assert.All(coordinates, coordinate => Assert.InRange(coordinate, 0, 150));
        }
    }

    [Fact]
    public void SharedControls_UseSoftSquareChecksAndFlatCards()
    {
        var extras = LoadView("Themes/DarkTheme.Extras.xaml");
        var checkBox = Assert.Single(Elements(extras, "Border"), element =>
            Attribute(element, "Name") == "Box");
        Assert.Equal("5", Attribute(checkBox, "CornerRadius"));

        var pages = LoadView("Views/MainWindowPages.xaml");
        var selectionMarker = Assert.Single(Elements(pages, "Border"), element =>
            Attribute(element, "Width") == "22" && Attribute(element, "Height") == "22");
        Assert.Equal("6", Attribute(selectionMarker, "CornerRadius"));

        var toggleCard = Assert.Single(Elements(pages, "Border"), element =>
            Attribute(element, "Name") == "Card" && Attribute(element, "Padding") == "18,14");
        Assert.Empty(Elements(toggleCard, "DropShadowEffect"));
    }

    [Fact]
    public void MainShell_UsesFrameRamSidebarNavigation()
    {
        var view = LoadView("Views/MainWindow.xaml");
        var root = Assert.Single(Elements(view, "Grid"), element =>
            Attribute(element, "Name") == "RootGrid");

        Assert.Contains(Elements(root, "ColumnDefinition"), element =>
            Attribute(element, "Width") == "240");

        var sidebar = Assert.Single(Elements(root, "Border"), element =>
            Attribute(element, "Name") == "SidebarPanel");
        Assert.Equal("Visible", Attribute(sidebar, "Visibility"));

        Assert.Contains(Elements(sidebar, "RadioButton"), element =>
            Attribute(element, "Style") == "{StaticResource SidebarNavigationButton}" &&
            Attribute(element, "IsChecked") == "{Binding IsDashboardPage, Mode=TwoWay}");

        Assert.DoesNotContain(Elements(view, "RadioButton"), element =>
            Attribute(element, "Style") == "{StaticResource EliteTopNav}");

        Assert.Contains(Elements(view, "TextBlock"), element =>
            Attribute(element, "Text") == "Центр управления");
    }

    [Fact]
    public void Installer_UsesCompactWizardAndPreservesExistingData()
    {
        var installer = File.ReadAllText(Path.Combine(RepositoryRoot(), "installer/WinOptimizer.iss"));
        Assert.Contains("WizardSizePercent=100", installer);
        Assert.Contains("Your settings and tweak backups will be preserved.", installer);
        Assert.Contains("DelTree(DataDir, True, True, True)", installer);
        Assert.Contains("if DirExists(DataDir)", installer);
    }

    [Fact]
    public void MainShell_UsesThreeRowLayoutForTopNavigationContentAndStatus()
    {
        var view = LoadView("Views/MainWindow.xaml");
        var content = Assert.Single(Elements(view, "Grid"), element =>
            Attribute(element, "Name") == "ContentHost");
        var rowDefinitions = Assert.Single(content.Elements(), element =>
            element.Name.LocalName.EndsWith("RowDefinitions", StringComparison.Ordinal));
        Assert.Equal(3, rowDefinitions.Elements().Count());
        Assert.Contains(Elements(content, "RowDefinition"), element =>
            Attribute(element, "Height") == "Auto");
        Assert.Contains(Elements(content, "Border"), element =>
            Attribute(element, "Grid.Row") == "2");
        Assert.Contains(Elements(content, "Grid"), element =>
            Attribute(element, "Grid.Row") == "1");
    }

    [Fact]
    public void SideMouseButtons_AreConnectedToNavigationHistory()
    {
        var codeBehind = File.ReadAllText(Path.Combine(RepositoryRoot(), "Views/MainWindow.xaml.cs"));

        Assert.Contains("private const int WmXButtonDown = 0x020B;", codeBehind);
        Assert.Contains("private const int XButton1 = 0x0001", codeBehind);
        Assert.Contains("private const int XButton2 = 0x0002", codeBehind);
        Assert.Contains("XButton1 => _viewModel.NavigateBack()", codeBehind);
        Assert.Contains("XButton2 => _viewModel.NavigateForward()", codeBehind);
        Assert.Contains("_windowSource?.AddHook(WindowProc)", codeBehind);
        Assert.Contains("_windowSource?.RemoveHook(WindowProc)", codeBehind);
    }

    [Fact]
    public void VersionAction_UsesInPlaceUpdateInsteadOfDownloadingSetup()
    {
        var document = LoadView("Views/MainWindow.xaml");

        Assert.Contains(Elements(document, "Button"), element =>
            Attribute(element, "Command") == "{Binding CheckUpdateCommand}" &&
            Attribute(element, "ToolTip") == "{Binding UpdateButtonToolTip}" &&
            Elements(element, "Image").Any(image =>
                Attribute(image, "Source") == "{StaticResource IconRefresh}"));

        Assert.DoesNotContain(Elements(document, "Button"), element =>
            Attribute(element, "Command") == "{Binding DownloadLatestVersionCommand}");
        Assert.DoesNotContain(Elements(document, "MenuItem"), element =>
            (Attribute(element, "Header") ?? "").Contains("Setup", StringComparison.OrdinalIgnoreCase) ||
            (Attribute(element, "Header") ?? "").Contains("(.exe)", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Dashboard_ShowsCoreInformationWithoutCollapsedLists()
    {
        var document = LoadView("Views/MainWindow.xaml");
        var dashboard = Assert.Single(Elements(document, "Grid"), element =>
            Attribute(element, "Visibility") == "{Binding IsDashboardPage, Converter={StaticResource BoolToVis}}");

        Assert.Empty(Elements(dashboard, "Expander"));
        Assert.Contains(Elements(dashboard, "Button"), element =>
            Attribute(element, "Command") == "{Binding RunDiagnosticsCommand}");
        Assert.Contains(Elements(dashboard, "ItemsControl"), element =>
            Attribute(element, "ItemsSource") == "{Binding AdditionalDrives}");
        Assert.Contains(Elements(dashboard, "TextBlock"), element =>
            Attribute(element, "Text") == "{Binding DashboardSnapshot.CpuSummary, TargetNullValue='…'}");
        Assert.Contains(Elements(dashboard, "TextBlock"), element =>
            Attribute(element, "Text") == "{Binding DiagnosticSummary}");
        Assert.Contains(Elements(dashboard, "Button"), element =>
            Attribute(element, "CommandParameter") == "System");
    }

    [Fact]
    public void ThemeManager_UsesFrameRamEmeraldPalette()
    {
        var source = File.ReadAllText(Path.Combine(RepositoryRoot(), "dll/WinOptimizer.Settings/ThemeManager.cs"));
        Assert.Contains("#39DDA7", source);
        Assert.Contains("#0B1118", source);
        Assert.Contains("#17996F", source);
        Assert.Contains("FrameRAM Aurora", source);
    }

    [Fact]
    public void FrameRamPalette_IsPresentInDarkTheme()
    {
        var theme = File.ReadAllText(Path.Combine(RepositoryRoot(), "Themes/DarkTheme.xaml"));
        Assert.Contains("#0B1118", theme);
        Assert.Contains("#0B1118", theme);
        Assert.Contains("#131D26", theme);
        Assert.Contains("#39DDA7", theme);
        Assert.Contains("#17996F", theme);
        Assert.Contains("AccentButton", theme);
        Assert.Contains("NavButton", theme);
    }

    [Fact] public void FirstSampleIsBaseline(){Assert.Null(new CpuUsageTracker().Update(100,200,100));}
    [Fact] public void CpuLoadUsesSystemTimeDeltas(){var t=new CpuUsageTracker();t.Update(100,200,100);Assert.Equal(80d,t.Update(120,260,140));}
    [Fact] public void CounterResetIsUnavailable(){var t=new CpuUsageTracker();t.Update(100,200,100);Assert.Null(t.Update(90,220,120));}

    [Fact]
    public void GpuTelemetry_ExposesWindowsDetectedDriverMetadata()
    {
        var service = File.ReadAllText(Path.Combine(
            UiStructureTests.RepositoryRoot(), "Services/GpuTelemetryService.cs"));

        Assert.Contains("Win32_VideoController", service);

        var snapshot = new GpuAdapterActivitySnapshot(0, null, DateTime.UtcNow)
        {
            AdapterName = "Test graphics adapter",
            DriverVersion = "31.0.15.1234",
            DriverStatus = "OK",
        };

        Assert.Equal("Test graphics adapter", snapshot.DisplayName);
        Assert.Equal("Драйвер Windows 31.0.15.1234 · OK", snapshot.DriverInfoText);
    }
}
