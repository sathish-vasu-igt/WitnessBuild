using System.Diagnostics;
using System.Text.Json;
using WitnessBuild;
using WitnessBuild.Stages;
using WitnessBuild.UI;

/// <summary>
/// Settings dialog shown before the pipeline runs.
/// Lets users configure Jenkins, Linux, PPT, script customization, and stage skip options.
/// Saves changes back to appsettings.json.
/// </summary>
internal sealed class SettingsForm : Form
{
    // ── Result ──
    public bool RunRequested { get; private set; }

    // ── Jenkins fields ──
    private readonly TextBox _txtJenkinsUrl = new();
    private readonly TextBox _txtJenkinsUser = new() { UseSystemPasswordChar = true };
    private readonly TextBox _txtJenkinsToken = new() { UseSystemPasswordChar = true };
    private readonly CheckBox _chkDeleteFailedBuilds = new()
    {
        Text = "Delete failed Jenkins builds (the console log is always saved to <Sysdev>\\failed-builds first)",
        AutoSize = true,
        Checked = true
    };
    private readonly CheckBox _chkShowCredentials = new()
    {
        Text = "Show User ID && API Token",
        AutoSize = true,
        Font = new Font("Segoe UI", 8.5f),
        ForeColor = Color.Gray
    };
    private readonly ComboBox _cmbJobPath = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Font = new Font("Consolas", 9.5f)
    };
    private readonly TextBox _txtJobFilter = new()
    {
        Font = new Font("Consolas", 9.5f),
        PlaceholderText = "Type to filter repos…"
    };
    private readonly Button _btnRefreshJobs = new()
    {
        Text = "🔄 Repos",
        Width = 80,
        Height = 26
    };
    private readonly Label _lblJobStatus = new()
    {
        AutoSize = true,
        ForeColor = Color.Gray,
        Font = new Font("Segoe UI", 8f),
        Padding = new Padding(0, 0, 0, 2)
    };
    private readonly TextBox _txtBuildTimeout = new();
    private readonly TextBox _txtWitnessTitle = new();
    private readonly TextBox _txtSysdevDir = new();

    // ── Branch selection ──
    private readonly ComboBox _cmbBranch = new()
    {
        DropDownStyle = ComboBoxStyle.DropDown,
        Font = new Font("Consolas", 9.5f),
        Width = 300
    };
    private readonly Button _btnRefreshBranches = new()
    {
        Text = "🔄 Refresh",
        Width = 90,
        Height = 26
    };
    private readonly Label _lblBranchStatus = new()
    {
        AutoSize = true,
        ForeColor = Color.Gray,
        Font = new Font("Segoe UI", 8f),
        Padding = new Padding(0, 0, 0, 2)
    };

    private const string AutoServiceBranch = "Auto (match Umbrella branch)";
    private readonly ComboBox _cmbServiceBranch = new()
    {
        DropDownStyle = ComboBoxStyle.DropDown,
        Font = new Font("Consolas", 9.5f),
        Width = 300,
        Margin = new Padding(0, 3, 3, 0)
    };
    private readonly Label _lblServiceBranchStatus = new()
    {
        AutoSize = true,
        ForeColor = Color.Gray,
        Font = new Font("Segoe UI", 8f),
        Padding = new Padding(0, 0, 0, 2)
    };
    private readonly TextBox _txtServiceOverrides = new()
    {
        Multiline = true,
        ScrollBars = ScrollBars.Vertical,
        Font = new Font("Consolas", 9f),
        Height = 42,
        MinimumSize = new Size(0, 42)
    };

    // ── Released files that replace papush output (e.g. legacy image from the PA release share) ──
    private readonly TextBox _txtReleasedArtifacts = new()
    {
        Multiline = true,
        ScrollBars = ScrollBars.Vertical,
        Font = new Font("Consolas", 9f),
        Height = 42,
        MinimumSize = new Size(0, 42)
    };

    // ── Job build parameters (loaded from the selected Jenkins job) ──
    private readonly FlowLayoutPanel _pnlBuildParams = new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        FlowDirection = FlowDirection.LeftToRight,
        WrapContents = true,
        Dock = DockStyle.Fill,
        Padding = new Padding(0, 2, 0, 2)
    };
    private readonly Button _btnLoadBuildParams = new()
    {
        Text = "🔄 Load",
        Width = 80,
        Height = 26
    };
    private readonly Label _lblBuildParamsStatus = new()
    {
        AutoSize = true,
        ForeColor = Color.Gray,
        Font = new Font("Segoe UI", 8f),
        Padding = new Padding(0, 0, 0, 2)
    };
    private readonly ToolTip _buildParamsToolTip = new();
    private Dictionary<string, string> _savedJobParameters = new(StringComparer.Ordinal);
    private readonly List<(JenkinsClient.JobParameterDefinition def, Control control)> _buildParamControls = [];

    // ── Linux / SSH fields ──
    private readonly TextBox _txtLinuxHost = new();
    private readonly TextBox _txtLinuxUser = new();
    private readonly TextBox _txtLinuxKeyPath = new();
    private readonly ComboBox _txtLinuxDestDir = new()
    {
        DropDownStyle = ComboBoxStyle.DropDown,
        Font = new Font("Consolas", 9.5f)
    };
    private readonly Button _btnFetchDirs = new()
    {
        Text = "📂",
        Width = 36,
        Height = 26,
        FlatStyle = FlatStyle.Flat,
        Font = new Font("Segoe UI", 10f)
    };

    // ── Custom Script fields ──
    private readonly Button _btnRunOnLinux = new()
    {
        Text = "▶ Run on Linux",
        Width = 150,
        Height = 32,
        BackColor = Color.FromArgb(0, 120, 80),
        ForeColor = Color.White,
        FlatStyle = FlatStyle.Flat,
        Font = new Font("Segoe UI", 10f, FontStyle.Bold)
    };
    private readonly RichTextBox _txtCustomScriptPreview = new()
    {
        Multiline = true,
        Height = 120,
        ScrollBars = RichTextBoxScrollBars.Both,
        ReadOnly = false,
        WordWrap = false,
        AcceptsTab = true,
        Font = new Font("Consolas", 9f),
        BackColor = Color.FromArgb(30, 30, 30),
        ForeColor = Color.FromArgb(220, 220, 220)
    };

    // ── PPT Slide fields ──
    private readonly TextBox _txtSlide1Title = new();
    private readonly TextBox _txtSlide1Subtitle = new();
    private readonly TextBox _txtSlide2Title = new();
    private readonly TextBox _txtSlide2Subtitle = new()
    {
        Multiline = true,
        Height = 60,
        ScrollBars = ScrollBars.Vertical,
        AcceptsReturn = true,
        Font = new Font("Consolas", 9.5f)
    };
    private readonly TextBox _txtSlide3Title = new();
    private readonly TextBox _txtSlide3Subtitle = new()
    {
        Multiline = true,
        Height = 60,
        ScrollBars = ScrollBars.Vertical,
        AcceptsReturn = true,
        Font = new Font("Consolas", 9.5f)
    };

    // ── PPT Design fields ──
    private readonly ComboBox _cmbPptSlideTheme = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Items = { "Dark Navy", "Midnight", "Charcoal", "Ocean Blue", "Forest Green", "Burgundy", "Slate", "Light", "Classic White", "Custom" },
        Width = 200
    };
    private readonly ComboBox _cmbPptFontFamily = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Items = { "Segoe UI", "Segoe UI Light", "Calibri", "Arial", "Consolas", "Verdana", "Tahoma", "Trebuchet MS" },
        Width = 200
    };
    private readonly NumericUpDown _nudPptFontSize = new() { Minimum = 18, Maximum = 54, Value = 36, Width = 80, Increment = 2 };
    private readonly Button _btnPptAccentColor = new()
    {
        Text = "", Width = 50, Height = 24, FlatStyle = FlatStyle.Flat,
        BackColor = Color.White
    };
    private readonly Button _btnPptBgColor = new()
    {
        Text = "", Width = 50, Height = 24, FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(32, 32, 48)
    };
    private readonly Button _btnPptTextColor = new()
    {
        Text = "", Width = 50, Height = 24, FlatStyle = FlatStyle.Flat,
        BackColor = Color.LightGray
    };
    private readonly Panel _pnlPptPreview = new()
    {
        Width = 420, Height = 80,
        BackColor = Color.FromArgb(32, 32, 48),
        BorderStyle = BorderStyle.FixedSingle
    };

    // ── Timing & Timeout fields ──
    private readonly NumericUpDown _nudSshTimeout = new() { Minimum = 10, Maximum = 3600, Value = 120, Width = 100, Increment = 10 };
    private readonly NumericUpDown _nudScpTimeout = new() { Minimum = 30, Maximum = 7200, Value = 600, Width = 100, Increment = 30 };
    private readonly NumericUpDown _nudJenkinsHttpTimeout = new() { Minimum = 5, Maximum = 300, Value = 30, Width = 100, Increment = 5 };
    private readonly NumericUpDown _nudJenkinsPollInterval = new() { Minimum = 1, Maximum = 60, Value = 5, Width = 100, Increment = 1 };
    private readonly NumericUpDown _nudFfmpegFramerate = new() { Minimum = 5, Maximum = 60, Value = 15, Width = 100, Increment = 5 };
    private readonly NumericUpDown _nudFfmpegStopTimeout = new() { Minimum = 10, Maximum = 300, Value = 60, Width = 100, Increment = 10 };
    private readonly NumericUpDown _nudRecordingDelay = new() { Minimum = 500, Maximum = 15000, Value = 3000, Width = 100, Increment = 500 };
    private readonly NumericUpDown _nudSlideHold = new() { Minimum = 1, Maximum = 30, Value = 5, Width = 100, Increment = 1 };
    private readonly NumericUpDown _nudTypingCharDelay = new() { Minimum = 5, Maximum = 200, Value = 20, Width = 100, Increment = 5 };
    private readonly NumericUpDown _nudTypingPostPause = new() { Minimum = 100, Maximum = 5000, Value = 1000, Width = 100, Increment = 100 };
    private readonly NumericUpDown _nudTypingPostExec = new() { Minimum = 100, Maximum = 10000, Value = 2000, Width = 100, Increment = 100 };

    // ── SSH test button ──
    private readonly Button _btnTestSsh = new()
    {
        Text = "🔌 Test SSH", Width = 110, Height = 30,
        FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0, 120, 80),
        ForeColor = Color.White, Font = new Font("Segoe UI", 9f)
    };
    private readonly Label _lblSshTestResult = new()
    {
        AutoSize = true, ForeColor = Color.Gray,
        Font = new Font("Segoe UI", 8.5f), Padding = new Padding(0, 6, 0, 0)
    };

    // ── AI Agent fields ──
    private readonly ComboBox _cmbAiProvider = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Items = { "None", "Ollama", "OpenAI", "AzureOpenAI", "AwsBedrock", "GitHubCopilot" },
        Width = 200
    };
    private readonly TextBox _txtAiEndpoint = new() { Width = 400 };
    private readonly TextBox _txtAiModel = new() { Width = 300 };
    private readonly TextBox _txtAiApiKey = new() { UseSystemPasswordChar = true, Width = 400 };
    private readonly NumericUpDown _nudAiTimeout = new() { Minimum = 10, Maximum = 300, Value = 60, Width = 100, Increment = 10 };
    private readonly TextBox _txtAwsRegion = new() { Width = 200 };
    private readonly TextBox _txtAwsAccessKey = new() { UseSystemPasswordChar = true, Width = 400 };
    private readonly TextBox _txtAwsSecretKey = new() { UseSystemPasswordChar = true, Width = 400 };
    private readonly Button _btnTestAi = new()
    {
        Text = "🤖 Test Connection", Width = 150, Height = 30,
        FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0, 120, 80),
        ForeColor = Color.White, Font = new Font("Segoe UI", 9f)
    };
    private readonly Label _lblAiTestResult = new()
    {
        AutoSize = true, ForeColor = Color.Gray,
        Font = new Font("Segoe UI", 8.5f), Padding = new Padding(0, 6, 0, 0),
        MaximumSize = new Size(800, 0)
    };
    private readonly Button _btnAiSetupGuide = new()
    {
        Text = "📖 Setup Guide", Width = 130, Height = 30,
        FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0, 90, 158),
        ForeColor = Color.White, Font = new Font("Segoe UI", 9f)
    };
    private readonly Button _btnAiChat = new()
    {
        Text = "💬 Ask AI", Width = 110, Height = 30,
        FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(88, 44, 131),
        ForeColor = Color.White, Font = new Font("Segoe UI", 9f)
    };



    // ── Buttons ──
    private readonly Button _btnSave = new() { Text = "💾  Save Settings", Width = 150, Height = 38 };
    private readonly Button _btnCancel = new() { Text = "Cancel", Width = 100, Height = 38 };

    // ── Run on Linux status ──
    private readonly Label _lblRunStatus = new()
    {
        AutoSize = true,
        ForeColor = Color.Gray,
        Font = new Font("Segoe UI", 9f),
        Padding = new Padding(0, 4, 0, 4),
        MaximumSize = new Size(900, 0)
    };

    // ── File Copy tab fields ──
    private readonly TextBox _txtCopySourcePath = new()
    {
        Font = new Font("Consolas", 9.5f),
        ReadOnly = true,
        PlaceholderText = @"Auto-filled from SSH Remote Dest Dir (e.g. /root/bak-make-acerest-installer/ACEREST3.0)"
    };
    private readonly TextBox _txtCopyDestPath = new()
    {
        Font = new Font("Consolas", 9.5f),
        Text = @"\\Data\Data02\SysDev",
        PlaceholderText = @"e.g. \\Data\Data02\SysDev"
    };
    private readonly TextBox _txtCopyFolderName = new()
    {
        Font = new Font("Consolas", 9.5f),
        PlaceholderText = "e.g. WitnessBuild_2026-04-20"
    };
    private readonly Button _btnBrowseDest = new()
    {
        Text = "...", Width = 36, Height = 26,
        FlatStyle = FlatStyle.Flat
    };
    private readonly Button _btnStartCopy = new()
    {
        Text = "📂  Start Copy",
        Width = 160,
        Height = 36,
        BackColor = Color.FromArgb(0, 120, 212),
        ForeColor = Color.White,
        FlatStyle = FlatStyle.Flat,
        Font = new Font("Segoe UI", 10f, FontStyle.Bold)
    };
    private readonly Label _lblCopyStatus = new()
    {
        AutoSize = true,
        ForeColor = Color.Gray,
        Font = new Font("Segoe UI", 9f),
        Padding = new Padding(0, 6, 0, 4),
        MaximumSize = new Size(900, 0)
    };
    private readonly ProgressBar _pgCopy = new()
    {
        Dock = DockStyle.Fill,
        Height = 22,
        Style = ProgressBarStyle.Continuous,
        Visible = false
    };
    // ── File Copy stage controls ──
    private readonly Label _lblCopyStage = new() { AutoSize = true, Dock = DockStyle.Top };
    private readonly Button _btnDiscoverServices = new()
    {
        Text = "🔍  Discover Services",
        Width = 180,
        Height = 30,
        BackColor = Color.FromArgb(0, 120, 80),
        ForeColor = Color.White,
        FlatStyle = FlatStyle.Flat,
        Font = new Font("Segoe UI", 9f, FontStyle.Bold)
    };
    private readonly Label _lblValidateResult = new()
    {
        AutoSize = true,
        ForeColor = Color.Gray,
        Font = new Font("Segoe UI", 9f),
        Padding = new Padding(0, 4, 0, 4),
        MaximumSize = new Size(900, 0)
    };
    // Discovery results grid
    private readonly DataGridView _dgvDiscovery = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        RowHeadersVisible = false,
        ReadOnly = false,
        Height = 200,
        MinimumSize = new Size(200, 150),
        BackgroundColor = Color.White,
        Font = new Font("Segoe UI", 9f)
    };
    // Discovered service items for copy
    private List<CopyServiceItem> _discoveredCopyItems = new();

    private List<string> _allJobs = new();
    private bool _isFilteringJobs;
    private readonly WitnessScriptTracker _tracker;
    private readonly string _appsettingsPath;

    public SettingsForm(Settings cfg, string appsettingsPath)
    {
        _appsettingsPath = appsettingsPath;
        _tracker = new WitnessScriptTracker(Path.GetDirectoryName(appsettingsPath) ?? Directory.GetCurrentDirectory());
        Text = "Witness Build — Settings";
        Size = new Size(1050, 800);
        MinimumSize = new Size(800, 600);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        Font = new Font("Segoe UI", 9.5f);
        BuildLayout(cfg);
        LoadFromSettings(cfg);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Layout
    // ══════════════════════════════════════════════════════════════════════

    private void BuildLayout(Settings cfg)
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };

        // ── Tab 1: Jenkins & General ──
        var tabJenkins = new TabPage("Jenkins / General");
        var panelJenkins = CreatePanel();
        int row = 0;

        AddSectionHeader(panelJenkins, "Jenkins Configuration", ref row);
        AddField(panelJenkins, "Jenkins URL:", _txtJenkinsUrl, ref row);
        AddField(panelJenkins, "User / API ID:", _txtJenkinsUser, ref row);
        AddField(panelJenkins, "API Token:", _txtJenkinsToken, ref row);
        panelJenkins.SetColumnSpan(_chkShowCredentials, 2);
        panelJenkins.Controls.Add(_chkShowCredentials, 1, row++);
        _chkShowCredentials.CheckedChanged += (_, _) =>
        {
            _txtJenkinsUser.UseSystemPasswordChar = !_chkShowCredentials.Checked;
            _txtJenkinsToken.UseSystemPasswordChar = !_chkShowCredentials.Checked;
        };

        // ── General section (moved up) ──
        AddSectionHeader(panelJenkins, "General", ref row);
        AddField(panelJenkins, "Witness Title:", _txtWitnessTitle, ref row);
        AddField(panelJenkins, "Sysdev Directory:", _txtSysdevDir, ref row);
        AddField(panelJenkins, "Build Timeout (s):", _txtBuildTimeout, ref row);
        AddField(panelJenkins, "On build failure:", _chkDeleteFailedBuilds, ref row);

        // ── Repository section with separate filter ──
        AddSectionHeader(panelJenkins, "Repository", ref row);
        AddFieldWithHint(panelJenkins, "Filter:", _txtJobFilter,
            "Type any text to filter the repo list below (e.g. 'exter', 'ACEREST')", ref row);

        var jobPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            Dock = DockStyle.Fill,
            Height = 32,
            WrapContents = false
        };
        _cmbJobPath.Width = 340;
        jobPanel.Controls.Add(_cmbJobPath);
        jobPanel.Controls.Add(_btnRefreshJobs);
        AddField(panelJenkins, "Job / Repo:", jobPanel, ref row);
        panelJenkins.SetColumnSpan(_lblJobStatus, 2);
        panelJenkins.Controls.Add(_lblJobStatus, 0, row++);
        _lblJobStatus.Text = "Select a repo or click Repos to fetch from Jenkins.";

        _btnRefreshJobs.Click += async (_, _) => await RefreshJobsAsync();
        _txtJobFilter.TextChanged += (_, _) => FilterJobDropdown();
        _cmbJobPath.SelectedIndexChanged += (_, _) =>
        {
            if (!_isFilteringJobs)
            {
                OnJobPathChanged();
                UpdatePptTitleFromRepo();
                _ = RefreshBranchesAsync();
            }
        };

        // ── Branch section ──
        AddSectionHeader(panelJenkins, "Branch Selection", ref row);
        var branchPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            Dock = DockStyle.Fill,
            Height = 32,
            WrapContents = false
        };
        branchPanel.Controls.Add(_cmbBranch);
        branchPanel.Controls.Add(_btnRefreshBranches);
        branchPanel.Controls.Add(new Label { Text = "Service builds from:", AutoSize = true, Margin = new Padding(24, 6, 4, 0) });
        branchPanel.Controls.Add(_cmbServiceBranch);
        AddField(panelJenkins, "Branch:", branchPanel, ref row);
        panelJenkins.SetColumnSpan(_lblBranchStatus, 2);
        panelJenkins.Controls.Add(_lblBranchStatus, 0, row++);
        _lblBranchStatus.Text = "Select a branch or click Refresh to fetch from Jenkins.";

        _btnRefreshBranches.Click += async (_, _) => await RefreshBranchesAsync();
        _cmbBranch.SelectedIndexChanged += (_, _) => { UpdateJobPathFromBranch(); UpdatePptTitleFromRepo(); UpdateServiceBranchHint(); };
        _cmbBranch.Leave += (_, _) => { UpdatePptTitleFromRepo(); UpdateServiceBranchHint(); };

        _cmbServiceBranch.Items.AddRange([AutoServiceBranch, "develop", "main"]);
        _cmbServiceBranch.SelectedIndex = 0;
        panelJenkins.SetColumnSpan(_lblServiceBranchStatus, 2);
        panelJenkins.Controls.Add(_lblServiceBranchStatus, 0, row++);
        _cmbServiceBranch.SelectedIndexChanged += (_, _) => UpdateServiceBranchHint();
        _cmbServiceBranch.TextChanged += (_, _) => UpdateServiceBranchHint();
        UpdateServiceBranchHint();

        AddFieldWithHint(panelJenkins, "Service overrides:", _txtServiceOverrides,
            "Optional, one per line: <param>=<Job>@<branch>, e.g. mysvc=Folder/OtherJob@release/1.2 (job without '/' = same folder as Repo; @branch optional).", ref row);

        // ── Build parameters section (only what the selected job defines) ──
        AddSectionHeader(panelJenkins, "Build Parameters", ref row);
        AddField(panelJenkins, "Job parameters:", _pnlBuildParams, ref row);
        _pnlBuildParams.Dock = DockStyle.None;
        _pnlBuildParams.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        _pnlBuildParams.Controls.Add(_btnLoadBuildParams);
        panelJenkins.SetColumnSpan(_lblBuildParamsStatus, 2);
        panelJenkins.Controls.Add(_lblBuildParamsStatus, 0, row++);
        _lblBuildParamsStatus.Text = "Select a branch (or click Load) to show this job's options, e.g. SkipAPITests. Unchanged options keep the Jenkins default.";
        _btnLoadBuildParams.Click += async (_, _) => await RefreshBuildParametersAsync();
        _cmbBranch.SelectedIndexChanged += async (_, _) => await RefreshBuildParametersAsync();
        Shown += async (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_cmbBranch.Text))
                await RefreshBuildParametersAsync();
        };

        tabJenkins.Controls.Add(WrapInScrollPanel(panelJenkins));
        tabs.TabPages.Add(tabJenkins);

        // ── Tab 2: PPT Slides ──
        var tabSlides = new TabPage("PPT Slides");
        var panelSlides = CreatePanel();
        row = 0;
        AddSectionHeader(panelSlides, "Slide 1 — Title Slide", ref row);
        AddFieldWithHint(panelSlides, "Title:", _txtSlide1Title,
            "Auto-filled from Repo + Branch. e.g. 'ACERESTCore Witness Build — release'", ref row);
        AddFieldWithHint(panelSlides, "Subtitle:", _txtSlide1Subtitle, "Placeholders: {RunId}", ref row);
        AddSectionHeader(panelSlides, "Slide 2 — Build In Progress", ref row);
        AddFieldWithHint(panelSlides, "Title:", _txtSlide2Title, "Placeholders: {BuildNumber}", ref row);
        AddFieldWithHint(panelSlides, "Subtitle:", _txtSlide2Subtitle,
            "Placeholders: {JobPath}, {BuildNumber}, {Timestamp}, {BuildUrl}", ref row);
        AddSectionHeader(panelSlides, "Slide 3 — Thank You", ref row);
        AddFieldWithHint(panelSlides, "Title:", _txtSlide3Title, "Final slide heading", ref row);
        AddFieldWithHint(panelSlides, "Subtitle:", _txtSlide3Subtitle,
            "Placeholders: {BuildNumber}, {Result}, {Duration}, {Timestamp}", ref row);

        // ── Slide Design (applied to the 3 witness slides) ──
        var sepDesign = new Label { AutoSize = false, Height = 2, Dock = DockStyle.Fill, BackColor = Color.FromArgb(60, 60, 60) };
        panelSlides.SetColumnSpan(sepDesign, 2); panelSlides.Controls.Add(sepDesign, 0, row++);
        AddSectionHeader(panelSlides, "Slide Design (Font & Colors)", ref row);
        _cmbPptSlideTheme.SelectedItem = "Dark Navy";
        _cmbPptFontFamily.SelectedItem = "Segoe UI";
        AddFieldWithHint(panelSlides, "Slide Theme:", _cmbPptSlideTheme,
            "Select a background theme — colors auto-apply (or pick Custom)", ref row);
        AddFieldWithHint(panelSlides, "Font Family:", _cmbPptFontFamily,
            "Font for title and subtitle text on all 3 witness slides", ref row);
        AddFieldWithHint(panelSlides, "Title Font Size:", _nudPptFontSize,
            "Title text size (subtitle auto-scales to 50%)", ref row);

        // Color pickers row
        var colorPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight, Dock = DockStyle.Fill, Height = 34, WrapContents = false
        };
        var lblBg = new Label { Text = "Slide Bg", AutoSize = true, ForeColor = Color.LightGray, Font = new Font("Segoe UI", 8f), Padding = new Padding(0, 5, 4, 0) };
        var lblTitle = new Label { Text = "Title", AutoSize = true, ForeColor = Color.LightGray, Font = new Font("Segoe UI", 8f), Padding = new Padding(12, 5, 4, 0) };
        var lblSub = new Label { Text = "Subtitle", AutoSize = true, ForeColor = Color.LightGray, Font = new Font("Segoe UI", 8f), Padding = new Padding(12, 5, 4, 0) };
        colorPanel.Controls.AddRange(new Control[] { lblBg, _btnPptBgColor, lblTitle, _btnPptAccentColor, lblSub, _btnPptTextColor });
        AddFieldWithHint(panelSlides, "Colors:", colorPanel,
            "Click each swatch to pick a custom color (auto-switches to Custom theme)", ref row);

        // Preview panel
        UpdatePptPreview();
        AddFieldWithHint(panelSlides, "Preview:", _pnlPptPreview,
            "Live preview of your slide design", ref row);

        // Wire theme dropdown
        _cmbPptSlideTheme.SelectedIndexChanged += (_, _) => ApplySlideThemePreset();

        // Wire color picker buttons
        _btnPptAccentColor.Click += (_, _) => PickPptColor(_btnPptAccentColor);
        _btnPptBgColor.Click += (_, _) => PickPptColor(_btnPptBgColor);
        _btnPptTextColor.Click += (_, _) => PickPptColor(_btnPptTextColor);

        // ── Separator ──
        var sep = new Label { AutoSize = false, Height = 2, Dock = DockStyle.Fill, BackColor = Color.FromArgb(60, 60, 60) };
        panelSlides.SetColumnSpan(sep, 2); panelSlides.Controls.Add(sep, 0, row++);

        // ── SSH & File Transfer ──
        AddSectionHeader(panelSlides, "SSH & File Transfer", ref row);
        AddFieldWithHint(panelSlides, "SSH Timeout (s):", _nudSshTimeout,
            "Max wait for SSH commands (default 120s)", ref row);
        AddFieldWithHint(panelSlides, "SCP Timeout (s):", _nudScpTimeout,
            "Max wait for file transfers (default 600s / 10 min)", ref row);

        // ── Jenkins Timing ──
        AddSectionHeader(panelSlides, "Jenkins Polling", ref row);
        AddFieldWithHint(panelSlides, "HTTP Timeout (s):", _nudJenkinsHttpTimeout,
            "Jenkins API request timeout (default 30s)", ref row);
        AddFieldWithHint(panelSlides, "Poll Interval (s):", _nudJenkinsPollInterval,
            "How often to check build status (default 5s)", ref row);

        // ── Recording & Video ──
        AddSectionHeader(panelSlides, "Recording & Video", ref row);
        AddFieldWithHint(panelSlides, "FFmpeg FPS:", _nudFfmpegFramerate,
            "Video capture framerate (default 15 fps)", ref row);
        AddFieldWithHint(panelSlides, "FFmpeg Stop (s):", _nudFfmpegStopTimeout,
            "Max wait for FFmpeg to finalize (default 60s)", ref row);
        AddFieldWithHint(panelSlides, "Start Delay (ms):", _nudRecordingDelay,
            "Delay after recording starts before pipeline continues (default 3000ms)", ref row);
        AddFieldWithHint(panelSlides, "Slide Hold (s):", _nudSlideHold,
            "How long to hold slides on screen for recording (default 5s)", ref row);

        // ── Typewriter Effect ──
        AddSectionHeader(panelSlides, "Typewriter Effect (Terminal)", ref row);
        AddFieldWithHint(panelSlides, "Char Delay (ms):", _nudTypingCharDelay,
            "Per-character typing speed in terminal (default 20ms)", ref row);
        AddFieldWithHint(panelSlides, "Pre-Exec Pause (ms):", _nudTypingPostPause,
            "Pause after typing before executing (default 1000ms)", ref row);
        AddFieldWithHint(panelSlides, "Post-Exec Pause (ms):", _nudTypingPostExec,
            "Pause after command executes to show results (default 2000ms)", ref row);

        tabSlides.Controls.Add(panelSlides);
        tabs.TabPages.Add(tabSlides);

        // ── Tab 3: SSH Connection + Run Pipeline ──
        var tabLinux = new TabPage("SSH / Run Pipeline");
        var panelLinux = CreatePanel();
        row = 0;
        AddSectionHeader(panelLinux, "SSH Connection", ref row);
        AddFieldWithHint(panelLinux, "Host:", _txtLinuxHost,
            "Linux machine for running scripts and pipeline (e.g. 10.230.161.134)", ref row);
        AddField(panelLinux, "User:", _txtLinuxUser, ref row);
        AddField(panelLinux, "SSH Key Path:", _txtLinuxKeyPath, ref row);
        AddFieldWithHint(panelLinux, "Remote Dest Dir:", _txtLinuxDestDir,
            "Select a folder from the Linux host (click 📂 to fetch)", ref row);
        AddFieldWithHint(panelLinux, "Released artifacts:", _txtReleasedArtifacts,
            "Optional. One file path per line (e.g. \\\\data\\shares\\PA\\Release\\...\\Tar Image\\<file>.tar.gz). " +
            "Replaces every same-named papush file before hashing. Empty = use papush output.", ref row);
        // SSH Test + Fetch dirs buttons
        var sshTestFlow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, Padding = new Padding(0) };
        sshTestFlow.Controls.Add(_btnTestSsh);
        sshTestFlow.Controls.Add(_btnFetchDirs);
        sshTestFlow.Controls.Add(_lblSshTestResult);
        _btnTestSsh.Click += async (_, _) => await TestSshConnectionAsync();
        _btnFetchDirs.Click += async (_, _) => await FetchRemoteDirsAsync();
        panelLinux.SetColumnSpan(sshTestFlow, 2);
        panelLinux.Controls.Add(sshTestFlow, 0, row++);

        // ── Run Pipeline section ──
        AddSectionHeader(panelLinux, "Run Pipeline", ref row);
        var runPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 4)
        };
        runPanel.Controls.Add(_btnRunOnLinux);
        panelLinux.SetColumnSpan(runPanel, 2);
        panelLinux.Controls.Add(runPanel, 0, row++);
        panelLinux.SetColumnSpan(_lblRunStatus, 2);
        panelLinux.Controls.Add(_lblRunStatus, 0, row++);
        _txtCustomScriptPreview.Dock = DockStyle.Fill;
        _txtCustomScriptPreview.MinimumSize = new Size(200, 200);
        _txtCustomScriptPreview.ReadOnly = true;
        panelLinux.SetColumnSpan(_txtCustomScriptPreview, 2);
        panelLinux.Controls.Add(_txtCustomScriptPreview, 0, row++);
        _btnRunOnLinux.Click += async (_, _) => await RunScriptOnLinuxVisibleAsync();

        tabLinux.Controls.Add(panelLinux);
        tabs.TabPages.Add(tabLinux);

        // ── Tab 4: File Copy (3-stage: Configure → Discover → Copy) ──
        var tabCopy = new TabPage("File Copy");

        // Master layout: 4 rows — stage label, stage 1 (auto), stage 2 grid (fill), stage 3 (fixed)
        var copyMaster = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(10, 6, 10, 4)
        };
        copyMaster.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // row 0: stage label
        copyMaster.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // row 1: stage 1 config
        copyMaster.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // row 2: stage 2 grid (fills)
        copyMaster.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));   // row 3: stage 3 execute

        // ── Row 0: Stage indicator ──
        _lblCopyStage.Text = "Stage 1 of 3 — Configure source & destination";
        _lblCopyStage.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
        _lblCopyStage.ForeColor = Color.FromArgb(0, 120, 212);
        _lblCopyStage.Padding = new Padding(0, 2, 0, 4);
        _lblCopyStage.AutoSize = true;
        _lblCopyStage.Dock = DockStyle.Fill;
        copyMaster.Controls.Add(_lblCopyStage, 0, 0);

        // ════════════════════════════════════════════════════════════
        // Row 1 — Stage 1: Source & Destination
        // ════════════════════════════════════════════════════════════
        var stage1Panel = new Panel { Dock = DockStyle.Fill, AutoSize = true };
        var stage1Table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 3,
            Padding = new Padding(4, 2, 4, 2)
        };
        stage1Table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));   // col 0: labels
        stage1Table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));    // col 1: fields
        stage1Table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));    // col 2: browse btn
        stage1Table.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        stage1Table.ForeColor = Color.Black;
        int s1r = 0;

        // Source Path (SSH) — read-only, spans col 1+2
        var lblSrc = new Label { Text = "Source Path (SSH):", AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, Padding = new Padding(0, 6, 0, 0) };
        _txtCopySourcePath.Dock = DockStyle.Fill;
        stage1Table.Controls.Add(lblSrc, 0, s1r);
        stage1Table.SetColumnSpan(_txtCopySourcePath, 2);
        stage1Table.Controls.Add(_txtCopySourcePath, 1, s1r);
        s1r++;
        var srcHint = new Label { Text = "Auto-filled from SSH Remote Dest Dir", AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 7.5f), Padding = new Padding(140, 0, 0, 0) };
        stage1Table.SetColumnSpan(srcHint, 3);
        stage1Table.Controls.Add(srcHint, 0, s1r++);

        // Destination Path — field in col 1, browse button in col 2
        var lblDest = new Label { Text = "Destination Path:", AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, Padding = new Padding(0, 6, 0, 0) };
        _txtCopyDestPath.Dock = DockStyle.Fill;
        _btnBrowseDest.Dock = DockStyle.Fill;
        _btnBrowseDest.Width = 34;
        _btnBrowseDest.Height = 26;
        _btnBrowseDest.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { Description = "Select destination folder", UseDescriptionForTitle = true };
            if (!string.IsNullOrWhiteSpace(_txtCopyDestPath.Text) && Directory.Exists(_txtCopyDestPath.Text.Trim()))
                dlg.InitialDirectory = _txtCopyDestPath.Text.Trim();
            if (dlg.ShowDialog() == DialogResult.OK)
                _txtCopyDestPath.Text = dlg.SelectedPath;
        };
        stage1Table.Controls.Add(lblDest, 0, s1r);
        stage1Table.Controls.Add(_txtCopyDestPath, 1, s1r);
        stage1Table.Controls.Add(_btnBrowseDest, 2, s1r);
        s1r++;
        var destHint = new Label { Text = @"Network share (e.g. \\Data\Data02\SysDev)", AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 7.5f), Padding = new Padding(140, 0, 0, 0) };
        stage1Table.SetColumnSpan(destHint, 3);
        stage1Table.Controls.Add(destHint, 0, s1r++);

        // Discover button + validation label
        stage1Table.SetColumnSpan(_btnDiscoverServices, 3);
        stage1Table.Controls.Add(_btnDiscoverServices, 0, s1r++);
        _lblValidateResult.Dock = DockStyle.Fill;
        stage1Table.SetColumnSpan(_lblValidateResult, 3);
        stage1Table.Controls.Add(_lblValidateResult, 0, s1r++);

        stage1Panel.Controls.Add(stage1Table);
        copyMaster.Controls.Add(stage1Panel, 0, 1);

        // ════════════════════════════════════════════════════════════
        // Row 2 — Stage 2: Discovery Results Grid
        // ════════════════════════════════════════════════════════════
        var stage2Panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 4) };

        // Header bar: label + Select All / Unselect All buttons
        var stage2Header = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 28,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0)
        };
        var stage2Label = new Label
        {
            Text = "Discovered Items (review & select):",
            AutoSize = true,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0, 90, 158),
            Padding = new Padding(0, 4, 12, 0)
        };
        var btnSelectAll = new Button
        {
            Text = "☑ Select All",
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8f),
            Height = 24,
            Margin = new Padding(0, 2, 4, 0),
            BackColor = Color.FromArgb(0, 120, 80),
            ForeColor = Color.White
        };
        var btnUnselectAll = new Button
        {
            Text = "☐ Unselect All",
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8f),
            Height = 24,
            Margin = new Padding(0, 2, 0, 0),
            BackColor = Color.FromArgb(180, 60, 60),
            ForeColor = Color.White
        };
        btnSelectAll.Click += (_, _) =>
        {
            foreach (DataGridViewRow row in _dgvDiscovery.Rows)
                row.Cells["Copy"].Value = true;
            _dgvDiscovery.RefreshEdit();
        };
        btnUnselectAll.Click += (_, _) =>
        {
            foreach (DataGridViewRow row in _dgvDiscovery.Rows)
                row.Cells["Copy"].Value = false;
            _dgvDiscovery.RefreshEdit();
        };
        stage2Header.Controls.Add(stage2Label);
        stage2Header.Controls.Add(btnSelectAll);
        stage2Header.Controls.Add(btnUnselectAll);

        _dgvDiscovery.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Copy", HeaderText = "✓", Width = 40, FillWeight = 5 });
        _dgvDiscovery.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Name", ReadOnly = true, FillWeight = 18 });
        _dgvDiscovery.Columns.Add(new DataGridViewTextBoxColumn { Name = "Category", HeaderText = "Category", ReadOnly = true, Width = 80, FillWeight = 8 });
        _dgvDiscovery.Columns.Add(new DataGridViewTextBoxColumn { Name = "Files", HeaderText = "Files", ReadOnly = true, Width = 50, FillWeight = 5 });
        _dgvDiscovery.Columns.Add(new DataGridViewTextBoxColumn { Name = "RemotePath", HeaderText = "Remote Path", ReadOnly = true, FillWeight = 24 });
        _dgvDiscovery.Columns.Add(new DataGridViewTextBoxColumn { Name = "DestFolder", HeaderText = "Destination Folder", ReadOnly = true, FillWeight = 32 });
        _dgvDiscovery.Columns.Add(new DataGridViewButtonColumn { Name = "Browse", HeaderText = "", Text = "...", UseColumnTextForButtonValue = true, Width = 36, FillWeight = 4 });
        _dgvDiscovery.Dock = DockStyle.Fill;
        _dgvDiscovery.Font = new Font("Segoe UI", 9f);
        _dgvDiscovery.DefaultCellStyle.Font = new Font("Segoe UI", 9f);
        _dgvDiscovery.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        _dgvDiscovery.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(240, 240, 240);
        _dgvDiscovery.EnableHeadersVisualStyles = false;
        _dgvDiscovery.RowTemplate.Height = 28;
        _dgvDiscovery.CellFormatting += (_, e) =>
        {
            if (e.CellStyle == null) return;
            var catCol = _dgvDiscovery.Columns["Category"];
            if (catCol != null && e.ColumnIndex == catCol.Index && e.Value is string cat)
            {
                e.CellStyle.ForeColor = cat switch
                {
                    "Service" => Color.FromArgb(0, 120, 80),
                    "Installer" => Color.FromArgb(0, 90, 158),
                    "BOM" => Color.FromArgb(180, 100, 0),
                    "Media" => Color.FromArgb(128, 0, 128),
                    "Scripts" => Color.FromArgb(100, 100, 0),
                    "Evidence" => Color.FromArgb(160, 0, 50),
                    _ => Color.Gray
                };
                e.CellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            }
            // Highlight missing dest folder in red
            var destCol = _dgvDiscovery.Columns["DestFolder"];
            if (destCol != null && e.ColumnIndex == destCol.Index && e.Value is string dv)
            {
                if (string.IsNullOrWhiteSpace(dv))
                    e.CellStyle.BackColor = Color.FromArgb(255, 230, 230);
                else if (!Directory.Exists(dv))
                    e.CellStyle.BackColor = Color.FromArgb(255, 255, 220);
                else
                    e.CellStyle.BackColor = Color.FromArgb(220, 255, 220);
            }
        };
        // Browse button click — folder select or create per row
        _dgvDiscovery.CellClick += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            var browseCol = _dgvDiscovery.Columns["Browse"];
            if (browseCol == null || e.ColumnIndex != browseCol.Index) return;

            var row = _dgvDiscovery.Rows[e.RowIndex];
            var currentPath = row.Cells["DestFolder"].Value as string ?? _txtCopyDestPath.Text.Trim();

            using var dlg = new FolderBrowserDialog
            {
                Description = $"Select or create destination folder for: {row.Cells["Name"].Value}",
                UseDescriptionForTitle = true
            };
            if (!string.IsNullOrWhiteSpace(currentPath) && Directory.Exists(currentPath))
                dlg.InitialDirectory = currentPath;
            else if (!string.IsNullOrWhiteSpace(_txtCopyDestPath.Text) && Directory.Exists(_txtCopyDestPath.Text.Trim()))
                dlg.InitialDirectory = _txtCopyDestPath.Text.Trim();

            if (dlg.ShowDialog() == DialogResult.OK)
            {
                row.Cells["DestFolder"].Value = dlg.SelectedPath;
                if (row.Tag is CopyServiceItem item)
                    item.DestinationFolder = dlg.SelectedPath;
            }
        };

        stage2Panel.Controls.Add(_dgvDiscovery);
        stage2Panel.Controls.Add(stage2Header);
        copyMaster.Controls.Add(stage2Panel, 0, 2);

        // ════════════════════════════════════════════════════════════
        // Row 3 — Stage 3: Execute Copy
        // ════════════════════════════════════════════════════════════
        var stage3Panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 4, 0, 0) };
        var stage3Flow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            Dock = DockStyle.Fill,
            WrapContents = true,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
            ForeColor = Color.Black,
            Padding = new Padding(0)
        };
        stage3Flow.Controls.Add(_btnStartCopy);
        _pgCopy.Width = 400;
        _pgCopy.Height = 22;
        _pgCopy.Margin = new Padding(12, 6, 0, 0);
        stage3Flow.Controls.Add(_pgCopy);
        _lblCopyStatus.Margin = new Padding(12, 6, 0, 0);
        stage3Flow.Controls.Add(_lblCopyStatus);

        stage3Panel.Controls.Add(stage3Flow);
        copyMaster.Controls.Add(stage3Panel, 0, 3);

        // Wire up events
        _btnStartCopy.Enabled = false;
        _btnDiscoverServices.Click += async (_, _) => await DiscoverAndValidateAsync();
        _btnStartCopy.Click += async (_, _) => await ExecuteFileCopyAsync();

        // Auto-fill source from Remote Dest Dir selection
        _txtLinuxDestDir.SelectedIndexChanged += (_, _) =>
        {
            if (_txtLinuxDestDir.SelectedItem is string sel && !string.IsNullOrWhiteSpace(sel))
                _txtCopySourcePath.Text = sel;
        };

        tabCopy.Controls.Add(copyMaster);
        tabs.TabPages.Add(tabCopy);

        // ── Tab 5: AI Agent ──
        var tabAi = new TabPage("AI Agent");
        var panelAi = CreatePanel();
        int aiRow = 0;
        AddFieldWithHint(panelAi, "AI Provider", _cmbAiProvider,
            "None = disabled | Ollama = local | OpenAI / Azure = cloud | AwsBedrock = AWS | GitHubCopilot = use your Copilot license", ref aiRow);
        AddFieldWithHint(panelAi, "Endpoint", _txtAiEndpoint,
            "Ollama: http://localhost:11434 | OpenAI: https://api.openai.com", ref aiRow);
        AddFieldWithHint(panelAi, "Model", _txtAiModel,
            "Ollama: phi3:medium | OpenAI: gpt-4o-mini | Azure: deployment name | Bedrock: anthropic.claude-3-5-sonnet-20241022-v2:0", ref aiRow);
        AddFieldWithHint(panelAi, "API Key", _txtAiApiKey,
            "OpenAI: API key | Azure: API key | GitHubCopilot: GitHub PAT (leave empty for Ollama / AWS)", ref aiRow);
        AddFieldWithHint(panelAi, "Timeout (seconds)", _nudAiTimeout,
            "Max wait for AI response (default 60s)", ref aiRow);

        // AWS Bedrock fields
        AddFieldWithHint(panelAi, "AWS Region", _txtAwsRegion,
            "AWS region for Bedrock (e.g. us-east-1, eu-west-1)", ref aiRow);
        AddFieldWithHint(panelAi, "AWS Access Key", _txtAwsAccessKey,
            "AWS IAM access key ID with bedrock:InvokeModel permission", ref aiRow);
        AddFieldWithHint(panelAi, "AWS Secret Key", _txtAwsSecretKey,
            "AWS IAM secret access key", ref aiRow);

        var aiTestPanel = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(0, 8, 0, 8) };
        _btnTestAi.Click += async (_, _) => await TestAiConnectionAsync();
        _btnAiSetupGuide.Click += (_, _) => ShowApiKeyGuide();
        _btnAiChat.Click += (_, _) => ShowAiChatbot();
        aiTestPanel.Controls.Add(_btnTestAi);
        aiTestPanel.Controls.Add(_btnAiSetupGuide);
        aiTestPanel.Controls.Add(_btnAiChat);
        aiTestPanel.Controls.Add(_lblAiTestResult);
        panelAi.Controls.Add(aiTestPanel);
        panelAi.SetRow(aiTestPanel, aiRow++);

        var aiInfoLabel = new Label
        {
            AutoSize = true, Dock = DockStyle.Top,
            Font = new Font("Segoe UI", 8.5f), ForeColor = Color.FromArgb(100, 100, 100),
            Padding = new Padding(0, 12, 0, 0),
            Text = "AI agents provide:\n" +
                   "• Script Parsing — LLM reads shell scripts instead of regex (fallback to regex if AI unavailable)\n" +
                   "• Build Failure Diagnosis — analyzes Jenkins console log and explains root cause\n" +
                   "• Evidence Summarization — generates auditor-friendly report from evidence manifest\n" +
                   "• Error Recovery — suggests fix steps when the pipeline fails\n\n" +
                   "Providers: Ollama (local) | OpenAI | Azure OpenAI | AWS Bedrock (Claude) | GitHub Copilot (use your license)\n" +
                   "All AI features are optional. Set Provider to 'None' to disable."
        };
        panelAi.Controls.Add(aiInfoLabel);
        panelAi.SetRow(aiInfoLabel, aiRow);

        _cmbAiProvider.SelectedIndexChanged += (_, _) =>
        {
            var provider = _cmbAiProvider.Text;
            var isNone = provider == "None";
            var isOllama = provider == "Ollama";
            var isBedrock = provider == "AwsBedrock";
            var isCopilot = provider == "GitHubCopilot";

            // Common fields
            _txtAiModel.Enabled = !isNone;
            _nudAiTimeout.Enabled = !isNone;
            _btnTestAi.Enabled = !isNone;

            // Endpoint — not needed for Bedrock (from region) or Copilot (fixed)
            _txtAiEndpoint.Enabled = !isNone && !isBedrock && !isCopilot;

            // API Key — needed for OpenAI, Azure, and Copilot (GitHub PAT)
            _txtAiApiKey.Enabled = !isNone && !isOllama && !isBedrock;

            // AWS fields — Bedrock only
            _txtAwsRegion.Enabled = isBedrock;
            _txtAwsAccessKey.Enabled = isBedrock;
            _txtAwsSecretKey.Enabled = isBedrock;

            // Auto-fill defaults per provider
            if (isOllama)
            {
                if (string.IsNullOrWhiteSpace(_txtAiEndpoint.Text) || _txtAiEndpoint.Text.Contains("amazonaws") || _txtAiEndpoint.Text.Contains("inference.ai"))
                    _txtAiEndpoint.Text = "http://localhost:11434";
                if (string.IsNullOrWhiteSpace(_txtAiModel.Text) || _txtAiModel.Text.Contains("anthropic") || _txtAiModel.Text.Contains("gpt"))
                    _txtAiModel.Text = "phi3:medium";
            }
            else if (isBedrock)
            {
                _txtAiEndpoint.Text = "(auto from region)";
                if (string.IsNullOrWhiteSpace(_txtAiModel.Text) || !_txtAiModel.Text.Contains('.'))
                    _txtAiModel.Text = "anthropic.claude-3-5-sonnet-20241022-v2:0";
                if (string.IsNullOrWhiteSpace(_txtAwsRegion.Text))
                    _txtAwsRegion.Text = "us-east-1";
            }
            else if (isCopilot)
            {
                _txtAiEndpoint.Text = "https://models.inference.ai.azure.com";
                if (string.IsNullOrWhiteSpace(_txtAiModel.Text) || _txtAiModel.Text.Contains("phi") || _txtAiModel.Text.Contains("anthropic."))
                    _txtAiModel.Text = "gpt-4o-mini";
            }
            else if (provider == "OpenAI")
            {
                if (string.IsNullOrWhiteSpace(_txtAiEndpoint.Text) || !_txtAiEndpoint.Text.Contains("openai"))
                    _txtAiEndpoint.Text = "https://api.openai.com";
                if (string.IsNullOrWhiteSpace(_txtAiModel.Text) || _txtAiModel.Text.Contains("anthropic") || _txtAiModel.Text.Contains("phi"))
                    _txtAiModel.Text = "gpt-4o-mini";
            }
        };

        tabAi.Controls.Add(panelAi);
        tabs.TabPages.Add(tabAi);

        // ── Buttons ──
        var btnPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Bottom,
            Height = 55,
            Padding = new Padding(8)
        };
        _btnCancel.Click += (_, _) => { RunRequested = false; Close(); };
        _btnSave.Click += (_, _) => SaveToFile(showConfirmation: true);
        btnPanel.Controls.Add(_btnSave);
        btnPanel.Controls.Add(_btnCancel);
        Controls.Add(btnPanel);
        Controls.Add(tabs);
        // Fill control must be docked last (front of z-order) so the bottom button bar doesn't cover it.
        tabs.BringToFront();
        CancelButton = _btnCancel;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Job / Branch helpers
    // ══════════════════════════════════════════════════════════════════════

    private string GetJobBasePath() => _cmbJobPath.Text.Trim();

    private string GetFullJobPath()
    {
        var basePath = GetJobBasePath();
        var branch = _cmbBranch.Text.Trim();
        return Settings.CombineJobPath(basePath, branch);
    }

    private string GetRepoDisplayName()
    {
        var basePath = GetJobBasePath();
        if (string.IsNullOrWhiteSpace(basePath)) return "";
        return basePath.Split('/', StringSplitOptions.RemoveEmptyEntries)[0];
    }

    /// <summary>
    /// Filters the Job/Repo dropdown based on the separate filter TextBox.
    /// Uses contains-matching so typing "exter" shows only repos containing "exter".
    /// </summary>
    private void FilterJobDropdown()
    {
        if (_isFilteringJobs || _allJobs.Count == 0)
            return;

        _isFilteringJobs = true;
        try
        {
            var filter = _txtJobFilter.Text.Trim();
            var previousSelection = _cmbJobPath.Text;

            _cmbJobPath.Items.Clear();

            var matches = string.IsNullOrWhiteSpace(filter)
                ? _allJobs
                : _allJobs.Where(j => j.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

            foreach (var match in matches)
                _cmbJobPath.Items.Add(match);

            // Restore previous selection if still in filtered list
            if (!string.IsNullOrWhiteSpace(previousSelection))
            {
                var idx = _cmbJobPath.FindStringExact(previousSelection);
                if (idx >= 0) _cmbJobPath.SelectedIndex = idx;
            }

            _lblJobStatus.Text = string.IsNullOrWhiteSpace(filter)
                ? $"✔ {_allJobs.Count} repo(s) loaded."
                : $"✔ {matches.Count} of {_allJobs.Count} repo(s) match '{filter}'.";
            _lblJobStatus.ForeColor = matches.Count > 0 ? Color.Green : Color.Orange;
        }
        finally
        {
            _isFilteringJobs = false;
        }
    }

    /// <summary>
    /// Auto-updates the PPT Slide 1 title and Witness Title based on repo + branch.
    /// e.g. "ACERESTCore UmbrellaChart Witness Build — proto/DAL-verification"
    /// </summary>
    private void UpdatePptTitleFromRepo()
    {
        var basePath = GetJobBasePath();
        var branch = _cmbBranch.Text.Trim();

        if (string.IsNullOrWhiteSpace(basePath))
            return;

        var segments = basePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        // Use only the last segment (actual repo name), e.g. "ACEREST.UmbrellaChart" → "ACEREST UmbrellaChart"
        var repoSegment = segments[^1];
        var repoDisplayName = repoSegment.Replace(".", " ").Replace("_", " ").Trim();

        var title = $"{repoDisplayName} Witness Build";

        if (!string.IsNullOrWhiteSpace(branch))
        {
            var decodedBranch = Uri.UnescapeDataString(branch);
            title += $" — {decodedBranch}";
        }

        _txtSlide1Title.Text = title;
        _txtWitnessTitle.Text = title;
    }

    private void OnJobPathChanged()
    {
        _cmbBranch.Items.Clear();
        _cmbBranch.Text = "";
        CaptureBuildParameterValues();
        _pnlBuildParams.Controls.Clear();
        _pnlBuildParams.Controls.Add(_btnLoadBuildParams);
        _buildParamControls.Clear();
    }

    private void UpdateJobPathFromBranch()
    {
        // Branch changed — clear any stale state
    }

    /// <summary>Selected service branch, or empty when Auto is chosen.</summary>
    private string GetSelectedServiceBranch()
    {
        var text = _cmbServiceBranch.Text.Trim();
        return string.IsNullOrWhiteSpace(text) || text == AutoServiceBranch ? "" : text;
    }

    private void UpdateServiceBranchHint()
    {
        var umbrella = _cmbBranch.Text.Trim();
        var selected = GetSelectedServiceBranch();
        if (string.IsNullOrWhiteSpace(umbrella) && string.IsNullOrWhiteSpace(selected))
        {
            _lblServiceBranchStatus.Text = "Latest successful service builds are taken from this branch.";
            return;
        }

        var effective = Uri.UnescapeDataString(JenkinsClient.ResolveServiceBranch(umbrella, selected));
        _lblServiceBranchStatus.Text = string.IsNullOrWhiteSpace(selected)
            ? $"Auto (default behaviour) → service versions from '{effective}' (main→main, others→develop)."
            : $"Service versions from '{effective}' (latest successful build, version read from its artifact).";
    }

    private void PopulateServiceBranches(IEnumerable<string> branches)
    {
        var current = GetSelectedServiceBranch();
        _cmbServiceBranch.Items.Clear();
        _cmbServiceBranch.Items.Add(AutoServiceBranch);
        foreach (var branch in new[] { "develop", "main" }.Concat(branches).Distinct(StringComparer.OrdinalIgnoreCase))
            _cmbServiceBranch.Items.Add(branch);
        SelectServiceBranch(current);
    }

    /// <summary>
    /// Selects via SelectedIndex (adding the item if needed): plain Text assignment on a
    /// ComboBox is reset to the selected item when its handle is created.
    /// </summary>
    private void SelectServiceBranch(string? branch)
    {
        var value = string.IsNullOrWhiteSpace(branch) ? AutoServiceBranch : branch.Trim();
        var idx = _cmbServiceBranch.FindStringExact(value);
        if (idx < 0)
            idx = _cmbServiceBranch.Items.Add(value);
        _cmbServiceBranch.SelectedIndex = idx;
    }

    private async Task RefreshJobsAsync()
    {
        var jenkinsUrl = _txtJenkinsUrl.Text.Trim().TrimEnd('/');
        var user = _txtJenkinsUser.Text.Trim();
        var token = _txtJenkinsToken.Text.Trim();

        if (string.IsNullOrWhiteSpace(jenkinsUrl) || string.IsNullOrWhiteSpace(user) ||
            string.IsNullOrWhiteSpace(token))
        {
            _lblJobStatus.Text = "⚠ Fill in Jenkins URL, User, and API Token first.";
            _lblJobStatus.ForeColor = Color.Orange;
            return;
        }

        _btnRefreshJobs.Enabled = false;
        _lblJobStatus.Text = "⏳ Fetching repos from Jenkins...";
        _lblJobStatus.ForeColor = Color.Gray;

        try
        {
            var tempCfg = new Settings
            {
                JenkinsUrl = jenkinsUrl,
                JenkinsUser = user,
                JenkinsToken = token,
                JobPath = ""
            };
            using var jenkins = new JenkinsClient(tempCfg);
            var jobs = await jenkins.FetchJobsRecursiveAsync();
            _allJobs = jobs;

            var currentText = _cmbJobPath.Text.Trim();
            _isFilteringJobs = true;
            _cmbJobPath.Items.Clear();
            foreach (var job in jobs)
                _cmbJobPath.Items.Add(job);
            _isFilteringJobs = false;

            if (!string.IsNullOrWhiteSpace(currentText))
            {
                var idx = _cmbJobPath.FindStringExact(currentText);
                // Re-selecting the same repo after a refresh must not clear the chosen branch.
                _isFilteringJobs = true;
                if (idx >= 0) _cmbJobPath.SelectedIndex = idx;
                _isFilteringJobs = false;
            }

            // Apply any existing filter
            if (!string.IsNullOrWhiteSpace(_txtJobFilter.Text))
                FilterJobDropdown();

            _lblJobStatus.Text = $"✔ {jobs.Count} repo(s) found.";
            _lblJobStatus.ForeColor = Color.Green;
        }
        catch (Exception ex)
        {
            _lblJobStatus.Text = $"✖ Failed: {ex.Message}";
            _lblJobStatus.ForeColor = Color.Red;
        }
        finally { _btnRefreshJobs.Enabled = true; }
    }

    private async Task RefreshBranchesAsync()
    {
        var jenkinsUrl = _txtJenkinsUrl.Text.Trim().TrimEnd('/');
        var user = _txtJenkinsUser.Text.Trim();
        var token = _txtJenkinsToken.Text.Trim();
        var jobBasePath = GetJobBasePath();

        if (string.IsNullOrWhiteSpace(jenkinsUrl) || string.IsNullOrWhiteSpace(user) ||
            string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(jobBasePath))
        {
            _lblBranchStatus.Text = "⚠ Fill in Jenkins URL, User, Token, and select a Repo first.";
            _lblBranchStatus.ForeColor = Color.Orange;
            return;
        }

        _btnRefreshBranches.Enabled = false;
        _lblBranchStatus.Text = "⏳ Fetching branches from Jenkins...";
        _lblBranchStatus.ForeColor = Color.Gray;

        try
        {
            var tempCfg = new Settings
            {
                JenkinsUrl = jenkinsUrl,
                JenkinsUser = user,
                JenkinsToken = token,
                JobPath = jobBasePath
            };
            using var jenkins = new JenkinsClient(tempCfg);
            var branches = await jenkins.FetchBranchesAsync(jobBasePath);
            _cmbBranch.Items.Clear();
            foreach (var branch in branches) _cmbBranch.Items.Add(branch);
            PopulateServiceBranches(branches);
            _lblBranchStatus.Text = $"✔ {branches.Count} branch(es) found.";
            _lblBranchStatus.ForeColor = Color.Green;
        }
        catch (Exception ex)
        {
            _lblBranchStatus.Text = $"✖ Failed: {ex.Message}";
            _lblBranchStatus.ForeColor = Color.Red;
        }
        finally { _btnRefreshBranches.Enabled = true; }
    }

    /// <summary>
    /// Loads the selected job's own Jenkins parameters (e.g. SkipAPITests) and shows a
    /// checkbox / dropdown / textbox for each. Jobs without such parameters show nothing.
    /// </summary>
    private async Task RefreshBuildParametersAsync()
    {
        var jenkinsUrl = _txtJenkinsUrl.Text.Trim().TrimEnd('/');
        var user = _txtJenkinsUser.Text.Trim();
        var token = _txtJenkinsToken.Text.Trim();
        var jobPath = GetFullJobPath();

        CaptureBuildParameterValues();

        if (string.IsNullOrWhiteSpace(jenkinsUrl) || string.IsNullOrWhiteSpace(user) ||
            string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(GetJobBasePath()) ||
            string.IsNullOrWhiteSpace(_cmbBranch.Text))
        {
            _lblBuildParamsStatus.Text = "⚠ Fill in Jenkins URL, User, Token, Repo and Branch first, then click Load.";
            _lblBuildParamsStatus.ForeColor = Color.Orange;
            return;
        }

        _btnLoadBuildParams.Enabled = false;
        _lblBuildParamsStatus.Text = "⏳ Loading job parameters from Jenkins...";
        _lblBuildParamsStatus.ForeColor = Color.Gray;

        try
        {
            var tempCfg = new Settings { JenkinsUrl = jenkinsUrl, JenkinsUser = user, JenkinsToken = token, JobPath = jobPath };
            using var jenkins = new JenkinsClient(tempCfg);
            var definitions = await jenkins.FetchJobParametersAsync();

            // Branch may have changed while loading — ignore stale results.
            if (!string.Equals(jobPath, GetFullJobPath(), StringComparison.Ordinal))
                return;

            ShowBuildParameters(definitions);
            _lblBuildParamsStatus.Text = definitions.Count == 0
                ? "✔ This job has no extra build parameters."
                : $"✔ {definitions.Count} parameter(s). Unchanged options keep the Jenkins default.";
            _lblBuildParamsStatus.ForeColor = Color.Green;
        }
        catch (Exception ex)
        {
            _lblBuildParamsStatus.Text = $"✖ Failed to load parameters: {ex.Message}";
            _lblBuildParamsStatus.ForeColor = Color.Red;
        }
        finally { _btnLoadBuildParams.Enabled = true; }
    }

    private void ShowBuildParameters(IReadOnlyList<JenkinsClient.JobParameterDefinition> definitions)
    {
        _pnlBuildParams.SuspendLayout();
        _pnlBuildParams.Controls.Clear();
        _pnlBuildParams.Controls.Add(_btnLoadBuildParams);
        _buildParamControls.Clear();

        foreach (var def in definitions)
        {
            var value = _savedJobParameters.TryGetValue(def.Name, out var saved) ? saved : def.DefaultValue;
            var tip = string.IsNullOrWhiteSpace(def.Description)
                ? $"{def.Name} (default: {def.DefaultValue})"
                : $"{def.Description}\n(default: {def.DefaultValue})";
            Control control;

            if (def.IsBoolean)
            {
                control = new CheckBox
                {
                    Text = def.Name,
                    AutoSize = true,
                    Checked = bool.TryParse(value, out var b) && b,
                    Margin = new Padding(0, 4, 24, 4)
                };
                _pnlBuildParams.Controls.Add(control);
            }
            else
            {
                var label = new Label { Text = $"{def.Name}:", AutoSize = true, Margin = new Padding(0, 7, 4, 4) };
                if (def.IsChoice)
                {
                    var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180, Margin = new Padding(0, 3, 24, 4) };
                    combo.Items.AddRange([.. def.Choices]);
                    var idx = def.Choices.ToList().FindIndex(c => string.Equals(c, value, StringComparison.Ordinal));
                    combo.SelectedIndex = idx >= 0 ? idx : (combo.Items.Count > 0 ? 0 : -1);
                    control = combo;
                }
                else
                {
                    control = new TextBox { Text = value, Width = 220, Margin = new Padding(0, 3, 24, 4) };
                }
                _buildParamsToolTip.SetToolTip(label, tip);
                _pnlBuildParams.Controls.Add(label);
                _pnlBuildParams.Controls.Add(control);
            }

            _buildParamsToolTip.SetToolTip(control, tip);
            _buildParamControls.Add((def, control));
        }

        _pnlBuildParams.ResumeLayout();
    }

    private static string GetBuildParameterControlValue(Control control) => control switch
    {
        CheckBox cb => cb.Checked ? "true" : "false",
        ComboBox combo => combo.SelectedItem?.ToString() ?? "",
        _ => control.Text.Trim()
    };

    /// <summary>
    /// Stores the values of the currently shown parameter controls. Only values that differ
    /// from the Jenkins default are kept, so untouched options never override Jenkins.
    /// </summary>
    private void CaptureBuildParameterValues()
    {
        foreach (var (def, control) in _buildParamControls)
        {
            var value = GetBuildParameterControlValue(control);
            if (string.Equals(value, def.DefaultValue, def.IsBoolean ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                _savedJobParameters.Remove(def.Name);
            else
                _savedJobParameters[def.Name] = value;
        }
    }

    private Dictionary<string, string> GetJobParameterValues()
    {
        CaptureBuildParameterValues();
        return new Dictionary<string, string>(_savedJobParameters, StringComparer.Ordinal);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Artifact download helpers
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>Builds a Settings using SSH fields (for Custom Script execution).</summary>
    private Settings BuildSshSettings() => new()
    {
        JenkinsUrl = _txtJenkinsUrl.Text.Trim().TrimEnd('/'),
        JenkinsUser = _txtJenkinsUser.Text.Trim(),
        JenkinsToken = _txtJenkinsToken.Text.Trim(),
        JobPath = GetFullJobPath(),
        LinuxHost = _txtLinuxHost.Text.Trim(),
        LinuxUser = _txtLinuxUser.Text.Trim(),
        LinuxKeyPath = ResolveKeyPath(_txtLinuxKeyPath.Text.Trim()),
        LinuxDestDir = _txtLinuxDestDir.Text.Trim(),
        SshPath = "ssh",
        ScpPath = "scp"
    };

    private string GetScriptsDir()
    {
        // Walk up from appsettings.json location to find the solution root (where .sln lives),
        // then use its Scripts/ folder. Falls back to a scripts/ folder next to appsettings.json.
        var startDir = Path.GetDirectoryName(_appsettingsPath) ?? Directory.GetCurrentDirectory();
        var dir = startDir;
        while (dir != null)
        {
            if (Directory.GetFiles(dir, "*.sln").Length > 0)
            {
                var solScripts = Path.Combine(dir, "Scripts");
                Directory.CreateDirectory(solScripts);
                return solScripts;
            }
            dir = Path.GetDirectoryName(dir);
        }
        var fallback = Path.Combine(startDir, "scripts");
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    /// <summary>
    /// Returns the witness script path based on the artifact filename.
    /// Each artifact produces its own witness file.
    /// e.g. Scripts/witness_make-acerest-papush.sh
    /// </summary>
    private string GetWitnessScriptPath(string artifactFileName = "")
    {
        var baseName = string.IsNullOrWhiteSpace(artifactFileName)
            ? "discovered"
            : Path.GetFileNameWithoutExtension(artifactFileName);
        var safeName = string.Join("_", baseName.Split(Path.GetInvalidFileNameChars()));
        return Path.Combine(GetScriptsDir(), $"witness_{safeName}.sh");
    }

    /// <summary>
    /// Builds a full Settings object with RunId and run directories for a complete pipeline run.
    /// </summary>
    private Settings BuildFullPipelineSettings()
    {
        var runId = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH-mm-ssZ");
        var sysdevBase = _txtSysdevDir.Text.Trim();
        if (string.IsNullOrWhiteSpace(sysdevBase))
            sysdevBase = Path.Combine(Directory.GetCurrentDirectory(), "sysdev");

        return new Settings
        {
            JenkinsUrl = _txtJenkinsUrl.Text.Trim().TrimEnd('/'),
            JenkinsUser = _txtJenkinsUser.Text.Trim(),
            JenkinsToken = _txtJenkinsToken.Text.Trim(),
            JobPath = GetFullJobPath(),
            JobBranch = _cmbBranch.Text.Trim(),
            ServiceBranch = GetSelectedServiceBranch(),
            ServiceOverrides = _txtServiceOverrides.Text.Trim(),
            JobParameters = GetJobParameterValues(),
            DeleteFailedBuilds = _chkDeleteFailedBuilds.Checked,
            BuildTimeoutSeconds = int.TryParse(_txtBuildTimeout.Text, out var t) ? t : 7200,
            SysdevBase = sysdevBase,
            RunId = runId,
            WitnessTitle = _txtWitnessTitle.Text.Trim(),
            Slide1Title = _txtSlide1Title.Text.Trim(),
            Slide1Subtitle = _txtSlide1Subtitle.Text.Trim(),
            Slide2Title = _txtSlide2Title.Text.Trim(),
            Slide2Subtitle = _txtSlide2Subtitle.Text.Trim(),
            Slide3Title = _txtSlide3Title.Text.Trim(),
            Slide3Subtitle = _txtSlide3Subtitle.Text.Trim(),
            LinuxHost = _txtLinuxHost.Text.Trim(),
            LinuxUser = _txtLinuxUser.Text.Trim(),
            LinuxKeyPath = ResolveKeyPath(_txtLinuxKeyPath.Text.Trim()),
            LinuxDestDir = _txtLinuxDestDir.Text.Trim(),
            ReleasedArtifacts = GetReleasedArtifactsSetting(),
            SshPath = "ssh",
            ScpPath = "scp",
            // Timing & timeouts
            SshTimeoutSeconds = (int)_nudSshTimeout.Value,
            ScpTimeoutSeconds = (int)_nudScpTimeout.Value,
            JenkinsHttpTimeoutSeconds = (int)_nudJenkinsHttpTimeout.Value,
            JenkinsPollIntervalSeconds = (int)_nudJenkinsPollInterval.Value,
            FfmpegFramerate = (int)_nudFfmpegFramerate.Value,
            FfmpegStopTimeoutSeconds = (int)_nudFfmpegStopTimeout.Value,
            RecordingDelayMs = (int)_nudRecordingDelay.Value,
            SlideHoldSeconds = (int)_nudSlideHold.Value,
            LinuxTypingDelayMs = (int)_nudTypingCharDelay.Value,
            LinuxCommandPauseMs = (int)_nudTypingPostPause.Value,
            LinuxPostExecPauseMs = (int)_nudTypingPostExec.Value,
            // PPT Design — required so colors/fonts picked in UI flow into the slides
            PptFontFamily = _cmbPptFontFamily.Text ?? "Segoe UI",
            PptFontSize = (int)_nudPptFontSize.Value,
            PptAccentColor = ColorToHex(_btnPptAccentColor.BackColor),
            PptBackgroundColor = ColorToHex(_btnPptBgColor.BackColor),
            PptTextColor = ColorToHex(_btnPptTextColor.BackColor)
        };
    }

    private static void EnsureRunDirectories(Settings cfg)
    {
        foreach (var dir in new[] { cfg.RunDir, cfg.JenkinsDir, cfg.ArtifactsDir, cfg.ScriptsDir, cfg.MediaDir })
            Directory.CreateDirectory(dir);
    }

    /// <summary>
    /// Complete "Run on Linux" flow:
    /// 1. Trigger Jenkins build + navigate console
    /// 2. Start PPT recording
    /// 3. Wait for build, get artifact
    /// 4. SSH: download artifact, run papush, discover services, witness script
    /// 5. Stop recording, save video, write evidence
    /// </summary>
    private async Task RunScriptOnLinuxVisibleAsync()
    {
        // ── Validate required fields ──
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(_txtJenkinsUrl.Text)) missing.Add("Jenkins URL");
        if (string.IsNullOrWhiteSpace(_txtJenkinsUser.Text)) missing.Add("User");
        if (string.IsNullOrWhiteSpace(_txtJenkinsToken.Text)) missing.Add("API Token");
        if (_cmbJobPath.SelectedIndex < 0 && string.IsNullOrWhiteSpace(_cmbJobPath.Text)) missing.Add("Job / Repo");
        if (string.IsNullOrWhiteSpace(_txtLinuxHost.Text)) missing.Add("SSH Host");
        if (string.IsNullOrWhiteSpace(_txtLinuxUser.Text)) missing.Add("SSH User");
        var keyPath = ResolveKeyPath(_txtLinuxKeyPath.Text.Trim());
        if (string.IsNullOrWhiteSpace(keyPath)) missing.Add("SSH Key Path");
        if (missing.Count > 0)
        {
            MessageBox.Show("Please fill in the following required fields:\n" +
                string.Join("\n", missing.Select(f => $"  {f}")),
                "Missing Required Fields", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // PowerPoint runs as a single process: closing any open PowerPoint window during
        // the run would also close the witness deck, so ask the user to close it first.
        if (Process.GetProcessesByName("POWERPNT").Length > 0 &&
            MessageBox.Show(
                "PowerPoint is already running.\n\n" +
                "The witness recording deck opens in the same PowerPoint process, so closing PowerPoint " +
                "during the run would also close the witness deck.\n\n" +
                "Close all PowerPoint windows first (recommended), then click Run again.\n\n" +
                "Continue anyway?",
                "PowerPoint Already Open", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        _btnRunOnLinux.Enabled = false;
        _lblRunStatus.Text = "Preparing...";
        _lblRunStatus.ForeColor = Color.Gray;

        // ── Build full settings with RunId + directories ──
        SaveToFile(showConfirmation: false);
        var cfg = BuildFullPipelineSettings();
        EnsureRunDirectories(cfg);

        var host = cfg.LinuxHost!;
        var user = cfg.LinuxUser!;
        var productName = "";
        var pushFolder = "";  // discovered dynamically from the papush script
        var remoteDir = $"/tmp/witness_run_{DateTime.Now:yyyyMMdd_HHmmss}";
        string? downloadedMakePaPushPath = null;

        PresentationManager? presentation = null;
        int buildNumber = 0;
        JenkinsBuildRunner.BuildResult? buildResult = null;
        string? artifactUrl = null;
        string? artifactFileName = null;
        string? buildUrl = null;

        try
        {
            // ══════════════════════════════════════════════════════════════
            // 1. Verify SSH connection
            // ══════════════════════════════════════════════════════════════
            _lblRunStatus.Text = $"Connecting to {user}@{host}...";
            var (sshCode, sshOut, _) = await SshHelper.RunSshAsync(cfg, "echo CONNECTED");
            //Linux skip 
            if (sshCode != 0 || !sshOut.Contains("CONNECTED"))
            {
                _lblRunStatus.Text = $"Cannot connect to {user}@{host}.";
                _lblRunStatus.ForeColor = Color.Red;
                MessageBox.Show($"Cannot connect to {user}@{host}.\nCheck SSH Connection settings.",
                    "SSH Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // ══════════════════════════════════════════════════════════════
            // 2. Open PowerPoint, create title slide, start recording
            // ══════════════════════════════════════════════════════════════
            _lblRunStatus.Text = "Opening PowerPoint & starting recording...";
            presentation = new PresentationManager(cfg);

            if (!await presentation.OpenAndCreateTitleSlideAsync())
                throw new InvalidOperationException("Failed to open PowerPoint.");

            await presentation.MaximizeFullScreenAsync();
            await presentation.StartRecordingAsync();
            await Task.Delay(4000);

            NativeMethods.MinimizeConsole();

            // ══════════════════════════════════════════════════════════════
            // 3. Trigger Jenkins build + navigate
            // ══════════════════════════════════════════════════════════════
            _lblRunStatus.Text = "Triggering Jenkins build...";
            _lblRunStatus.ForeColor = Color.Gray;

            using var buildRunner = new JenkinsBuildRunner(cfg);
            var buildStart = DateTimeOffset.UtcNow;

            (buildNumber, buildUrl) = await buildRunner.TriggerAndWaitForStartAsync();

            // Add "Build In Progress" slide
            await presentation.BringToForegroundAsync();
            presentation.AddBuildInProgressSlide(cfg.JobPath, buildNumber, buildUrl);
            await Task.Delay(5000);
            await presentation.MinimizeAsync();

            // Open build console in browser (Jenkins navigation)
            _lblRunStatus.Text = $"Build #{buildNumber} started — navigating to console...";
            await JenkinsBuildRunner.OpenBuildConsoleAsync(buildUrl);

            // Wait for build completion
            _lblRunStatus.Text = $"Waiting for build #{buildNumber} to complete...";
            buildResult = await buildRunner.WaitForCompletionAsync(buildNumber, buildUrl, buildStart);

            // ── Check for build failure — delete build, stop recording, clean up ──
            if (buildResult.HasValue && buildResult.Value.Result != "SUCCESS")
            {
                throw new InvalidOperationException(
                    $"Jenkins build #{buildNumber} failed with result: {buildResult.Value.Result}");
            }

            // Navigate to build main page (shows artifacts)
            await JenkinsBuildRunner.OpenBuildMainPageAsync(buildUrl);

            // Get artifact URL from the completed build
            (artifactUrl, artifactFileName) = await buildRunner.GetMakePapushArtifactUrlAsync(buildNumber);

            if (string.IsNullOrWhiteSpace(artifactUrl) || string.IsNullOrWhiteSpace(artifactFileName))
            {
                throw new InvalidOperationException(
                    $"Build #{buildNumber} completed ({buildResult.Value.Result}) but no papush artifact found.");
            }

            _lblRunStatus.Text = $"Build #{buildNumber} done ({buildResult.Value.Result}). Artifact: {artifactFileName}";
            _lblRunStatus.ForeColor = Color.FromArgb(0, 120, 80);

            // ══════════════════════════════════════════════════════════════
            // 4. SSH: Download artifact on Linux, run papush
            // ══════════════════════════════════════════════════════════════
            _lblRunStatus.Text = $"Downloading {artifactFileName} on Linux...";
            await SshHelper.RunSshAsync(cfg, $"mkdir -p '{remoteDir}'");
            var remoteScript = $"{remoteDir}/{artifactFileName}";
            var jenkinsUser = cfg.JenkinsUser;
            var jenkinsToken = cfg.JenkinsToken;
            var wgetAuth = !string.IsNullOrWhiteSpace(jenkinsUser) && !string.IsNullOrWhiteSpace(jenkinsToken)
                ? $"--user='{EscapeBashString(jenkinsUser)}' --password='{EscapeBashString(jenkinsToken)}'"
                : "";
            var (sc, _, se) = await SshHelper.RunSshAsync(cfg,
                $"wget --no-check-certificate {wgetAuth} -O '{remoteScript}' '{artifactUrl}' 2>&1");
            if (sc != 0)
                throw new InvalidOperationException($"Download failed on Linux: {se.Trim()}");
            await SshHelper.RunSshAsync(cfg, $"chmod +x '{remoteScript}'");

            // Create timestamp marker for fallback service discovery
            await SshHelper.RunSshAsync(cfg, "touch /tmp/.witness_start");

            // Upload released files (if configured) while the papush runs
            var releasedStagedDir = $"/tmp/witness_released_{DateTime.Now:yyyyMMdd_HHmmss}";
            var releasedStagingTask = cfg.ReleasedArtifactPaths.Count > 0
                ? StageReleasedArtifactsAsync(cfg, releasedStagedDir)
                : null;

            // Launch papush in visible terminal
            _lblRunStatus.Text = $"Running {artifactFileName} in terminal...";
            _lblRunStatus.ForeColor = Color.FromArgb(0, 120, 80);

            var sshArgs = $"-o StrictHostKeyChecking=no -o ServerAliveInterval=30 -o ServerAliveCountMax=120 -t";
            if (!string.IsNullOrWhiteSpace(keyPath))
                sshArgs += $" -i \"{keyPath}\"";

            var escapedArtifact = EscapeBashString(artifactFileName);
            var papushResultId = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var remotePapushResult = $"/tmp/papush_result_{papushResultId}.txt";
            var papushRunnerSb = new System.Text.StringBuilder();
            papushRunnerSb.AppendLine("#!/bin/bash");
            papushRunnerSb.AppendLine("export TERM=xterm");
            papushRunnerSb.AppendLine($"RESULT_FILE='{remotePapushResult}'");
            papushRunnerSb.AppendLine("echo 'STATUS=RUNNING' > \"$RESULT_FILE\"");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine("printf '\\033[1;36m==========================================================='");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine($"printf '\\033[1;36m  Witness Build - Running {escapedArtifact}'");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine($"printf '\\033[1;33m  Host: \\033[1;37m{EscapeBashString(user)}@{EscapeBashString(host)}'");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine("printf '\\033[1;33m  Started: \\033[1;37m'$(date)");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine("printf '\\033[1;36m===========================================================\\033[0m'");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine($"sleep {(double)_nudTypingPostExec.Value / 1000.0:F2}");
            papushRunnerSb.AppendLine();
            var cdCmd = $"cd '{EscapeBashString(remoteDir)}'";
            papushRunnerSb.AppendLine($"printf '\\n\\033[1;32m%s@%s:\\033[1;34m%s\\033[0m\\n' \"$(whoami)\" \"$(hostname)\" \"$(pwd)\"");
            papushRunnerSb.AppendLine($"printf '\\033[1;32m$ \\033[0m'");
            papushRunnerSb.AppendLine($"echo '{EscapeBashString(cdCmd)}' | while IFS= read -r -n1 c; do printf \"%s\" \"$c\"; sleep {(double)_nudTypingCharDelay.Value / 1000.0:F3}; done");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine($"sleep {(double)_nudTypingPostPause.Value / 1000.0:F2}");
            papushRunnerSb.AppendLine(cdCmd);
            papushRunnerSb.AppendLine();
            var bashExecCmd = $"bash '{EscapeBashString(artifactFileName)}'";
            papushRunnerSb.AppendLine($"printf '\\n\\033[1;32m%s@%s:\\033[1;34m%s\\033[0m\\n' \"$(whoami)\" \"$(hostname)\" \"$(pwd)\"");
            papushRunnerSb.AppendLine($"printf '\\033[1;32m$ \\033[0m'");
            papushRunnerSb.AppendLine($"echo '{EscapeBashString(bashExecCmd)}' | while IFS= read -r -n1 c; do printf \"%s\" \"$c\"; sleep {(double)_nudTypingCharDelay.Value / 1000.0:F3}; done");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine($"sleep {(double)_nudTypingPostPause.Value / 1000.0:F2}");
            papushRunnerSb.AppendLine(bashExecCmd);
            papushRunnerSb.AppendLine("EXIT_CODE=$?");
            papushRunnerSb.AppendLine($"_FAILED_CMD='bash {escapedArtifact}'");
            if (releasedStagingTask != null)
                papushRunnerSb.Append(BuildReleasedArtifactsStep(releasedStagedDir,
                    cfg.ReleasedArtifactPaths.Select(Path.GetFileName).OfType<string>(),
                    (double)_nudTypingCharDelay.Value / 1000.0, (double)_nudTypingPostPause.Value / 1000.0));
            papushRunnerSb.AppendLine();
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine("if [ $EXIT_CODE -eq 0 ]; then");
            papushRunnerSb.AppendLine("  echo 'STATUS=SUCCESS' > \"$RESULT_FILE\"");
            papushRunnerSb.AppendLine("  printf '\\033[1;36m===========================================================\\033[0m'");
            papushRunnerSb.AppendLine("  echo ''");
            papushRunnerSb.AppendLine("  printf '\\033[1;32m  SUCCESS  Finished: \\033[1;37m'$(date)'\\033[0m'");
            papushRunnerSb.AppendLine("  echo ''");
            papushRunnerSb.AppendLine("  printf '\\033[1;36m===========================================================\\033[0m'");
            papushRunnerSb.AppendLine("else");
            papushRunnerSb.AppendLine("  echo 'STATUS=FAILED' > \"$RESULT_FILE\"");
            papushRunnerSb.AppendLine("  echo \"EXIT_CODE=$EXIT_CODE\" >> \"$RESULT_FILE\"");
            papushRunnerSb.AppendLine("  echo \"FAILED_CMD=$_FAILED_CMD\" >> \"$RESULT_FILE\"");
            papushRunnerSb.AppendLine("  printf '\\033[1;31m===========================================================\\033[0m'");
            papushRunnerSb.AppendLine("  echo ''");
            papushRunnerSb.AppendLine("  printf '\\033[1;31m  FAILED (exit code '$EXIT_CODE') — '$(date)'\\033[0m'");
            papushRunnerSb.AppendLine("  echo ''");
            papushRunnerSb.AppendLine("  printf '\\033[1;31m===========================================================\\033[0m'");
            papushRunnerSb.AppendLine("fi");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine("echo ''");
            papushRunnerSb.AppendLine("sleep 5");

            var tempPapushRunner = Path.Combine(Path.GetTempPath(), $"papush_runner_{papushResultId}.sh");
            File.WriteAllText(tempPapushRunner, papushRunnerSb.ToString().Replace("\r\n", "\n"), new System.Text.UTF8Encoding(false));
            var remotePapushRunner = $"/tmp/papush_runner_{papushResultId}.sh";

            var (runSc, _, runSe) = await SshHelper.RunScpAsync(cfg, tempPapushRunner, remotePapushRunner);
            try { File.Delete(tempPapushRunner); } catch { }
            if (runSc != 0)
                throw new InvalidOperationException($"Failed to upload runner: {runSe.Trim()}");
            await SshHelper.RunSshAsync(cfg, $"chmod +x '{remotePapushRunner}'");

            var batFile = Path.Combine(Path.GetTempPath(), $"papush_run_{papushResultId}.bat");
            File.WriteAllText(batFile, $"@echo off\ncolor 0A\ntitle Witness Build - {artifactFileName}\nssh {sshArgs} {user}@{host} \"bash '{remotePapushRunner}'\"\n");

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c start /max /wait \"Witness Build\" cmd /c \"{batFile}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            var startTime = DateTime.Now;
            var proc = Process.Start(psi);
            if (proc == null)
                throw new InvalidOperationException("Failed to launch SSH terminal window.");

            await Task.Run(() => proc.WaitForExit());
            try { File.Delete(batFile); } catch { }
            try { await SshHelper.RunSshAsync(cfg, $"rm -f '{remotePapushRunner}'"); } catch { }
            var totalMin = (DateTime.Now - startTime).TotalMinutes;

            // Surface an upload failure of released artifacts (the terminal only shows a short reason)
            if (releasedStagingTask != null)
                await releasedStagingTask;

            // Check result file
            var (prc, presult, _) = await SshHelper.RunSshAsync(cfg, $"cat '{remotePapushResult}' 2>/dev/null");
            try { await SshHelper.RunSshAsync(cfg, $"rm -f '{remotePapushResult}'"); } catch { }

            if (prc == 0 && !string.IsNullOrWhiteSpace(presult))
            {
                var presultLines = presult.Split('\n', StringSplitOptions.TrimEntries);
                var pstatus = presultLines.FirstOrDefault(l => l.StartsWith("STATUS="))?["STATUS=".Length..];
                if (pstatus == "FAILED")
                {
                    var pexitCode = presultLines.FirstOrDefault(l => l.StartsWith("EXIT_CODE="))?["EXIT_CODE=".Length..] ?? "?";
                    var pfailedCmd = presultLines.FirstOrDefault(l => l.StartsWith("FAILED_CMD="))?["FAILED_CMD=".Length..] ?? "(unknown)";
                    throw new InvalidOperationException($"PaPush script FAILED (exit code {pexitCode}): {pfailedCmd}");
                }
                else if (pstatus != "SUCCESS")
                    throw new InvalidOperationException("Terminal closed before script completed.");
            }
            else
                throw new InvalidOperationException("Terminal closed before script completed.");

            // ══════════════════════════════════════════════════════════════
            // 5. Discover services + generate witness script
            // ══════════════════════════════════════════════════════════════
            _lblRunStatus.Text = $"Script completed in {totalMin:F1} min. Discovering services...";
            _lblRunStatus.ForeColor = Color.Gray;

            // Download papush script for local parsing (try SCP first, fall back to HTTP)
            var tempLocalScript = Path.Combine(Path.GetTempPath(), $"papush_{artifactFileName}");
            var dlTask = SshHelper.RunScpDownloadAsync(cfg, remoteScript, tempLocalScript);

            // While SCP downloads, we can't do much else — await it
            var (dlc, _, _) = await dlTask;
            if (dlc != 0)
            {
                try
                {
                    using var http = new HttpClient();
                    if (!string.IsNullOrWhiteSpace(jenkinsUser) && !string.IsNullOrWhiteSpace(jenkinsToken))
                    {
                        var authBytes = System.Text.Encoding.ASCII.GetBytes($"{jenkinsUser}:{jenkinsToken}");
                        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", Convert.ToBase64String(authBytes));
                    }
                    await using var dlStream = await http.GetStreamAsync(artifactUrl);
                    await using var fs = File.Create(tempLocalScript);
                    await dlStream.CopyToAsync(fs);
                }
                catch { }
            }
            downloadedMakePaPushPath = File.Exists(tempLocalScript) ? tempLocalScript : null;

            // Parse push folder locally (fast — no SSH needed)
            if (!string.IsNullOrWhiteSpace(downloadedMakePaPushPath))
            {
                var parsedFolder = ScriptBuilder.ParsePushFolderFromScript(downloadedMakePaPushPath);
                _lblRunStatus.Text = $"Parsed push folder: {parsedFolder ?? "(not found)"}";
                if (string.IsNullOrWhiteSpace(pushFolder) && !string.IsNullOrWhiteSpace(parsedFolder))
                    pushFolder = parsedFolder;

                // AI-enhanced script parsing (fallback to regex result above)
                if (string.IsNullOrWhiteSpace(pushFolder))
                {
                    try
                    {
                        var aiCfg = cfg.BuildAiConfig();
                        if (aiCfg.Provider != AiService.Provider.None)
                        {
                            using var ai = new AiService(aiCfg);
                            var scriptContent = await File.ReadAllTextAsync(downloadedMakePaPushPath);
                            var aiResult = await ai.ParseScriptAsync(scriptContent);
                            if (aiResult?.PushFolder is not null)
                            {
                                pushFolder = aiResult.PushFolder;
                                _lblRunStatus.Text = $"🤖 AI parsed push folder: {pushFolder}";
                                Console.WriteLine($"[AI] Script parsing found push folder: {pushFolder}");
                            }
                        }
                    }
                    catch (Exception aiEx) { Console.WriteLine($"[AI] Script parse failed (using regex fallback): {aiEx.Message}"); }
                }

                // AI fallback: find push folder from remote directory listing
                if (string.IsNullOrWhiteSpace(pushFolder))
                {
                    try
                    {
                        var aiCfg = cfg.BuildAiConfig();
                        if (aiCfg.Provider != AiService.Provider.None)
                        {
                            _lblRunStatus.Text = "🤖 AI searching for push folder on remote server...";
                            var (lsCode, lsOut, _) = await SshHelper.RunSshAsync(cfg,
                                "find /root -maxdepth 4 -type d 2>/dev/null | sort | head -200");
                            if (lsCode == 0 && !string.IsNullOrWhiteSpace(lsOut))
                            {
                                using var ai = new AiService(aiCfg);
                                var scriptText = await File.ReadAllTextAsync(downloadedMakePaPushPath);
                                var aiFolder = await ai.FindPushFolderAsync(lsOut, scriptText);
                                if (aiFolder is not null)
                                {
                                    pushFolder = aiFolder;
                                    _lblRunStatus.Text = $"🤖 AI found push folder: {pushFolder}";
                                    Console.WriteLine($"[AI] Push folder discovery: {pushFolder}");
                                }
                            }
                        }
                    }
                    catch (Exception aiEx) { Console.WriteLine($"[AI] Push folder discovery failed: {aiEx.Message}"); }
                }
            }

            // Resolve output folders via SSH + discover services in one flow
            var candidateFolders = new List<string>();
            if (!string.IsNullOrWhiteSpace(downloadedMakePaPushPath))
            {
                _lblRunStatus.Text = "Resolving output folders and discovering services...";
                var resolved = await ScriptBuilder.ResolveOutputFoldersViaSshAsync(cfg, downloadedMakePaPushPath);
                if (resolved.Count > 0)
                    _lblRunStatus.Text = $"Found {resolved.Count} candidate folder(s)";
                foreach (var f in resolved)
                    if (!candidateFolders.Contains(f, StringComparer.OrdinalIgnoreCase))
                        candidateFolders.Add(f);
            }
            if (!string.IsNullOrWhiteSpace(pushFolder) &&
                !candidateFolders.Contains(pushFolder, StringComparer.OrdinalIgnoreCase))
                candidateFolders.Add(pushFolder);

            var services = new List<ScriptBuilder.DiscoveredService>();
            var discoveryRoot = pushFolder;

            foreach (var folder in candidateFolders)
            {
                _lblRunStatus.Text = $"Discovering services in {folder}...";
                services = await ScriptBuilder.DiscoverRemoteServicesAsync(cfg, folder);
                if (services.Count > 0) { discoveryRoot = folder; break; }
            }

            // Fallback: broad search + quick retry (reduced from 4×10s to 3×5s)
            if (services.Count == 0)
            {
                _lblRunStatus.Text = "Searching server for service folders...";
                // Combine both find commands in a single SSH call
                var (fc, tmpOut, _) = await SshHelper.RunSshAsync(cfg,
                    "find /root -maxdepth 5 -type d \\( -name 'Image' -o -name '*_Image' -o -name 'Iso Image' -o -name 'Iso_Image' -o -name 'Src' \\) -newer /tmp/.witness_start 2>/dev/null | " +
                    "sed 's|/[^/]*$||' | sed 's|/[^/]*$||' | sort -u | head -5; " +
                    "if [ $? -ne 0 ] || [ -z \"$(find /root -maxdepth 5 -type d \\( -name 'Image' -o -name '*_Image' \\) -newer /tmp/.witness_start 2>/dev/null | head -1)\" ]; then " +
                    "find /root -maxdepth 5 -type d \\( -name 'Image' -o -name '*_Image' -o -name 'Iso Image' -o -name 'Iso_Image' \\) -mmin -60 2>/dev/null | " +
                    "sed 's|/[^/]*$||' | sed 's|/[^/]*$||' | sort -u | head -5; fi");

                if (fc == 0 && !string.IsNullOrWhiteSpace(tmpOut))
                {
                    foreach (var dir in tmpOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (candidateFolders.Contains(dir, StringComparer.OrdinalIgnoreCase)) continue;
                        _lblRunStatus.Text = $"Trying {dir}...";
                        services = await ScriptBuilder.DiscoverRemoteServicesAsync(cfg, dir);
                        if (services.Count > 0) { discoveryRoot = dir; break; }
                    }
                }
            }

            if (services.Count == 0)
            {
                for (int attempt = 1; attempt <= 3; attempt++)
                {
                    _lblRunStatus.Text = $"Waiting for folders to appear... ({attempt}/3)";
                    await Task.Delay(5_000);
                    foreach (var folder in candidateFolders)
                    {
                        services = await ScriptBuilder.DiscoverRemoteServicesAsync(cfg, folder);
                        if (services.Count > 0) { discoveryRoot = folder; break; }
                    }
                    if (services.Count > 0) break;
                }
            }

            string comparisonWarning = "";
            int preCompareCount = services.Count;
            if (services.Count > 0 && !string.IsNullOrWhiteSpace(downloadedMakePaPushPath))
            {
                var comparison = ScriptBuilder.CompareServicesByArtifact(services, downloadedMakePaPushPath);
                // Only use filtered list if matching actually found services;
                // if comparison dropped everything, keep the original discovered list
                if (comparison.Matched.Count > 0)
                    services = comparison.Matched;

                if (comparison.DeclaredButNotFound.Count > 0 || comparison.FoundButNotDeclared.Count > 0)
                {
                    var parts = new List<string>();
                    if (comparison.DeclaredButNotFound.Count > 0)
                        parts.Add($"Missing on server: {string.Join(", ", comparison.DeclaredButNotFound)}");
                    if (comparison.FoundButNotDeclared.Count > 0)
                        parts.Add($"Extra on server: {string.Join(", ", comparison.FoundButNotDeclared.Select(s => s.ServiceFolder))}");
                    comparisonWarning = string.Join("\n", parts);
                }
            }

            if (services.Count > 0)
            {
                if (!string.IsNullOrEmpty(comparisonWarning))
                {
                    Console.WriteLine($"[info] Folder comparison differences (continuing automatically):\n{comparisonWarning}");
                    _lblRunStatus.Text = $"Note: {comparisonWarning.Split('\n')[0]} — continuing with {services.Count} matched service(s)";
                }

                // Generate witness script
                string? consoleUrl = null;
                var jbu = JenkinsClient.BuildJobBaseUrl(cfg.JenkinsUrl, cfg.JobPath);
                consoleUrl = $"{jbu}/{buildNumber}/console";

                var script = ScriptBuilder.GenerateDiscoveredScript(discoveryRoot, services, consoleUrl, productName, artifactUrl, artifactFileName);
                var scriptPath = GetWitnessScriptPath(artifactFileName);
                File.WriteAllText(scriptPath, script, new System.Text.UTF8Encoding(false));
                _txtCustomScriptPreview.Text = script;

                _tracker.TrackScript(artifactUrl, GetFullJobPath(), scriptPath, script,
                    services.Select(s => s.ServiceFolder).ToList());

                // Verify recording is still running before witness script
                presentation.EnsureRecordingActive();

                // Run witness script in terminal
                _lblRunStatus.Text = "Running witness script in terminal...";
                _lblRunStatus.ForeColor = Color.FromArgb(0, 120, 80);
                await RunWitnessScriptInTerminalAsync(cfg, scriptPath);
            }
            else
            {
                // ── AI fallback: generate witness script when discovery fails ──
                string? aiScript = null;
                try
                {
                    var aiCfg = cfg.BuildAiConfig();
                    if (aiCfg.Provider != AiService.Provider.None)
                    {
                        _lblRunStatus.Text = "🤖 AI generating witness script (discovery failed)...";
                        _lblRunStatus.ForeColor = Color.FromArgb(180, 120, 0);

                        // Get remote directory listing for AI to analyze
                        var searchRoot = !string.IsNullOrWhiteSpace(pushFolder) ? pushFolder : "/root";
                        var (dirCode, dirOut, _) = await SshHelper.RunSshAsync(cfg,
                            $"find {searchRoot} -maxdepth 5 -type f \\( -name '*.tar.gz' -o -name '*.tgz' -o -name '*.iso' \\) 2>/dev/null | head -100; " +
                            $"echo '---DIRS---'; find {searchRoot} -maxdepth 4 -type d 2>/dev/null | head -200");

                        var scriptText = !string.IsNullOrWhiteSpace(downloadedMakePaPushPath) && File.Exists(downloadedMakePaPushPath)
                            ? await File.ReadAllTextAsync(downloadedMakePaPushPath) : "";

                        if (dirCode == 0 && !string.IsNullOrWhiteSpace(dirOut))
                        {
                            using var ai = new AiService(aiCfg);
                            string? consoleUrl2 = null;
                            var jbu2 = JenkinsClient.BuildJobBaseUrl(cfg.JenkinsUrl, cfg.JobPath);
                            consoleUrl2 = $"{jbu2}/{buildNumber}/console";

                            aiScript = await ai.GenerateWitnessScriptAsync(
                                scriptText, dirOut, pushFolder ?? searchRoot,
                                buildNumber, consoleUrl2, artifactFileName);
                        }
                    }
                }
                catch (Exception aiEx) { Console.WriteLine($"[AI] Witness script generation failed: {aiEx.Message}"); }

                if (!string.IsNullOrWhiteSpace(aiScript))
                {
                    _lblRunStatus.Text = "🤖 AI-generated witness script — running in terminal...";
                    _lblRunStatus.ForeColor = Color.FromArgb(0, 120, 80);

                    var scriptPath = GetWitnessScriptPath(artifactFileName);
                    // Add AI-generated header warning
                    var header = "#!/usr/bin/env bash\n" +
                        "# ⚠ AI-GENERATED WITNESS SCRIPT\n" +
                        "# Service discovery failed — this script was generated by AI.\n" +
                        $"# Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n" +
                        "# Review the commands below for correctness.\n\n";
                    var finalScript = aiScript.StartsWith("#!/") ? aiScript : header + aiScript;
                    File.WriteAllText(scriptPath, finalScript, new System.Text.UTF8Encoding(false));
                    _txtCustomScriptPreview.Text = finalScript;

                    _tracker.TrackScript(artifactUrl, GetFullJobPath(), scriptPath, finalScript, new List<string> { "(AI-generated)" });

                    presentation.EnsureRecordingActive();
                    await RunWitnessScriptInTerminalAsync(cfg, scriptPath);
                }
                else
                {
                    var triedFolders = candidateFolders.Count > 0
                        ? string.Join(", ", candidateFolders)
                        : "(none — script parsing found no output folders)";
                    _lblRunStatus.Text = $"Script succeeded but no service folders found. Tried: {triedFolders}";
                    _lblRunStatus.ForeColor = Color.Orange;
                    MessageBox.Show(
                        $"No services with Image/ or Src/ folders were found.\n\n" +
                        $"Push folder (parsed): {pushFolder}\n" +
                        $"Candidate folders tried:\n{string.Join("\n", candidateFolders.Select(f => $"  {f}"))}\n\n" +
                        "The witness script could not be generated.\n" +
                        "Check that the papush script ran successfully and created the expected folder structure.",
                        "No Services Found", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }

            // ══════════════════════════════════════════════════════════════
            // 6. Finalize: Thank You slide, stop recording, save video, evidence
            // ══════════════════════════════════════════════════════════════
            if (releasedStagingTask != null)
                try { await SshHelper.RunSshAsync(cfg, $"rm -rf '{releasedStagedDir}'"); } catch { }
            await FinalizeRecordingAndEvidence(presentation, cfg, buildResult);

            var statusMsg = $"Done! Build #{buildNumber} ({buildResult.Value.Result})";
            if (services.Count > 0)
                statusMsg += $" — {services.Count} service(s) witnessed.";
            statusMsg += $"\nEvidence saved: {cfg.RunDir}";
            statusMsg += $"\nVideo: {Path.Combine(cfg.MediaDir, $"recording_{cfg.RunId}.mp4")}";
            if (!string.IsNullOrEmpty(comparisonWarning))
                statusMsg += $"\n{comparisonWarning}";
            _lblRunStatus.Text = statusMsg;
            _lblRunStatus.ForeColor = Color.Green;
        }
        catch (Exception ex)
        {
            _lblRunStatus.Text = $"Failed: {ex.Message}";
            _lblRunStatus.ForeColor = Color.Red;

            // A build Jenkins reported as SUCCESS is kept, with its local evidence;
            // only builds that failed (or never completed) are rolled back.
            var buildSucceeded = buildResult.HasValue &&
                string.Equals(buildResult.Value.Result, "SUCCESS", StringComparison.OrdinalIgnoreCase);

            // ── Stop recording and close PPT FIRST ──
            if (presentation != null)
            {
                try
                {
                    await presentation.StopRecordingNoSaveAsync();
                    await presentation.ClosePresentationAsync();
                }
                catch (Exception recEx) { Console.WriteLine($"[warn] Failed to close PowerPoint: {recEx.Message}"); }
            }

            // ── Delete the failed Jenkins build and reset build number ──
            var cleanupMsg = "";
            if (buildNumber > 0 && buildSucceeded)
            {
                cleanupMsg = $"\n\n✔ Jenkins build #{buildNumber} succeeded and was kept (the failure happened in a later step)." +
                             $"\n✔ Evidence kept: {cfg.RunDir}";
                Console.WriteLine($"> Keeping successful Jenkins build #{buildNumber} and run folder {cfg.RunDir}.");
            }
            else if (buildNumber > 0)
            {
                // Preserve the evidence of WHY the build failed before anything is deleted.
                var (logPath, errorLines) = await SaveFailedBuildConsoleAsync(cfg, buildNumber);
                if (logPath is not null)
                    cleanupMsg += $"\n\n📄 Jenkins console saved: {logPath}";
                if (errorLines.Count > 0)
                    cleanupMsg += "\n\nLast error lines from the Jenkins log:\n" + string.Join("\n", errorLines.Select(l => $"  {l}"));
            }

            if (buildNumber > 0 && !buildSucceeded && !cfg.DeleteFailedBuilds)
            {
                cleanupMsg += $"\n\n✔ Jenkins build #{buildNumber} kept for analysis (\"Delete failed Jenkins builds\" is off).";
            }
            else if (buildNumber > 0 && !buildSucceeded)
            {
                try
                {
                    using var jenkins = new JenkinsClient(cfg);
                    var deleted = await jenkins.DeleteBuildAsync(buildNumber);
                    cleanupMsg += deleted
                        ? $"\n\n✔ Build #{buildNumber} deleted. The next run gets a new build number " +
                          "(numbers are not reused: GitOps branches and artifacts are named after them)."
                        : $"\n\n⚠ Could not delete build #{buildNumber}.";

                    // Navigate browser to the previous build
                    if (deleted)
                    {
                        var prevBuild = buildNumber - 1;
                        if (prevBuild > 0)
                        {
                            var prevUrl = $"{jenkins.JobBaseUrl}/{prevBuild}/";
                            try { Process.Start(new ProcessStartInfo(prevUrl) { UseShellExecute = true }); }
                            catch { }
                        }
                        else
                        {
                            try { Process.Start(new ProcessStartInfo($"{jenkins.JobBaseUrl}/") { UseShellExecute = true }); }
                            catch { }
                        }
                    }
                }
                catch (Exception delEx)
                {
                    cleanupMsg += $"\n\n⚠ Failed cleanup: {delEx.Message}";
                }
            }

            // ── Delete local run directory (kept when the Jenkins build succeeded) ──
            if (!buildSucceeded && !string.IsNullOrWhiteSpace(cfg.RunDir) && Directory.Exists(cfg.RunDir))
            {
                try { Directory.Delete(cfg.RunDir, recursive: true); Console.WriteLine($"> Cleaned up local run dir: {cfg.RunDir}"); }
                catch (Exception cleanEx) { Console.WriteLine($"[warn] Could not clean run dir: {cleanEx.Message}"); }
            }

            // ── Clean remote folder ──
            try { await SshHelper.RunSshAsync(BuildSshSettings(), $"rm -rf '{remoteDir}'"); } catch { }

            // ── AI Agent: diagnose failure and suggest recovery ──
            var aiDiagnosis = "";
            try
            {
                var aiCfg = cfg.BuildAiConfig();
                if (aiCfg.Provider != AiService.Provider.None)
                {
                    using var ai = new AiService(aiCfg);

                    // Build failure diagnosis — if we have a Jenkins console log
                    if (buildNumber > 0)
                    {
                        try
                        {
                            using var jenkins2 = new JenkinsClient(cfg);
                            var logUrl = $"{jenkins2.JobBaseUrl}/{buildNumber}/consoleText";
                            var consoleLog = await jenkins2.Http.GetStringAsync(logUrl);
                            var diagnosis = await ai.DiagnoseBuildFailureAsync(consoleLog);
                            if (diagnosis is not null)
                                aiDiagnosis += $"\n\n🤖 AI Build Diagnosis:\n{diagnosis}";
                        }
                        catch { /* best-effort */ }
                    }

                    // Error recovery suggestions
                    var recovery = await ai.SuggestRecoveryAsync(ex.Message, $"Stage: pipeline, BuildNumber: {buildNumber}, Job: {cfg.JobPath}");
                    if (recovery is not null)
                        aiDiagnosis += $"\n\n🤖 AI Recovery Suggestion:\n{recovery}";
                }
            }
            catch { /* AI is best-effort, never blocks cleanup */ }

            // ── Show error dialog LAST — after all cleanup is done ──
            NativeMethods.RestoreConsole();
            this.TopMost = true;
            this.BringToFront();
            this.Activate();
            MessageBox.Show(this, $"Run failed:\n{ex.Message}{cleanupMsg}{aiDiagnosis}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            this.TopMost = false;
        }
        finally
        {
            _btnRunOnLinux.Enabled = true;
            presentation?.Dispose();
            // Cleanup temp run folder
            try { await SshHelper.RunSshAsync(BuildSshSettings(), $"rm -rf '{remoteDir}'"); } catch { }
            if (!string.IsNullOrWhiteSpace(downloadedMakePaPushPath) && downloadedMakePaPushPath.StartsWith(Path.GetTempPath()))
                try { File.Delete(downloadedMakePaPushPath); } catch { }
        }
    }

    /// <summary>
    /// Saves the failed build's Jenkins console to &lt;Sysdev&gt;\failed-builds (outside the run folder,
    /// which is deleted on failure) and returns the last error-looking lines for the error dialog.
    /// </summary>
    private static async Task<(string? path, List<string> errorLines)> SaveFailedBuildConsoleAsync(Settings cfg, int buildNumber)
    {
        string? log = null;
        try
        {
            using var jenkins = new JenkinsClient(cfg);
            log = await jenkins.GetConsoleTextAsync(buildNumber);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[warn] Could not download console of build #{buildNumber}: {ex.Message}");
            var streamed = Path.Combine(cfg.JenkinsDir, "console.log");
            if (File.Exists(streamed))
                try { log = await File.ReadAllTextAsync(streamed); } catch { }
        }

        if (string.IsNullOrWhiteSpace(log))
            return (null, []);

        string? path = null;
        try
        {
            var dir = Path.Combine(cfg.SysdevBase, "failed-builds");
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, $"{cfg.RunId}_build{buildNumber}_console.log");
            await File.WriteAllTextAsync(path, log);
            Console.WriteLine($"> Failed build console saved: {path}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[warn] Could not save failed build console: {ex.Message}");
        }

        var errorPattern = new System.Text.RegularExpressions.Regex(
            @"(error|failed|failure|exception|script returned exit code|exit code [1-9])",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var timestamp = new System.Text.RegularExpressions.Regex(@"^\[\d{4}-\d\d-\d\dT[^\]]*\]\s*");
        var errorLines = log.Split('\n')
            .Select(l => timestamp.Replace(l.TrimEnd('\r'), "").Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("+ ") && !l.StartsWith("ha:") && errorPattern.IsMatch(l))
            .TakeLast(10)
            .Select(l => l.Length > 180 ? l[..180] + "…" : l)
            .ToList();

        return (path, errorLines);
    }

    /// <summary>
    /// Finalize: bring PPT to foreground, add Thank You slide, stop recording,
    /// save video in MP4 format, write evidence hashes and manifest.
    /// </summary>
    private async Task FinalizeRecordingAndEvidence(
        PresentationManager presentation, Settings cfg, JenkinsBuildRunner.BuildResult? buildResult)
    {
        NativeMethods.RestoreConsole();

        // Try to add Thank You slide — but don't let COM errors lose the recording
        try
        {
            presentation.EnsurePresentationOpen();
            await presentation.MaximizeFullScreenAsync();
            await presentation.BringToForegroundAsync();

            if (buildResult.HasValue)
                presentation.AddThankYouSlide(
                    buildResult.Value.BuildNumber,
                    buildResult.Value.Result,
                    buildResult.Value.BuildDuration);
            else
                presentation.AddThankYouSlide(0, "N/A", TimeSpan.Zero);

            // Hold Thank You slide on screen long enough for the recording to capture it
            await Task.Delay(5000);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[warn] Failed to add Thank You slide: {ex.Message}");
            // Continue — recording must still be saved
        }

        // Always stop and save the recording, even if Thank You slide failed
        await presentation.StopRecordingAndSaveAsync();

        // Verify video file exists
        var videoPath = Path.Combine(cfg.MediaDir, $"recording_{cfg.RunId}.mp4");
        if (File.Exists(videoPath))
        {
            var fi = new FileInfo(videoPath);
            Console.WriteLine($"> Video file: {videoPath} ({fi.Length / 1024:N0} KB)");
        }
        else
        {
            // Check for other video extensions (PPT might export as .wmv etc.)
            var videoDir = cfg.MediaDir;
            if (Directory.Exists(videoDir))
            {
                var videoFiles = Directory.GetFiles(videoDir, "recording_*.*");
                if (videoFiles.Length > 0)
                    Console.WriteLine($"> Video file(s): {string.Join(", ", videoFiles.Select(f => $"{Path.GetFileName(f)} ({new FileInfo(f).Length / 1024:N0} KB)"))}");
                else
                    Console.WriteLine("[warn] No video file found after recording stopped!");
            }
        }

        if (buildResult.HasValue)
        {
            var evidenceWriter = new EvidenceWriter(cfg);
            evidenceWriter.Write(buildResult.Value);

            // AI evidence summarization (best-effort)
            try
            {
                var aiCfg = cfg.BuildAiConfig();
                if (aiCfg.Provider != AiService.Provider.None)
                {
                    var manifestPath = Path.Combine(cfg.RunDir, "manifest.json");
                    if (File.Exists(manifestPath))
                    {
                        using var ai = new AiService(aiCfg);
                        var manifest = await File.ReadAllTextAsync(manifestPath);
                        var summary = await ai.SummarizeEvidenceAsync(
                            manifest, buildResult.Value.BuildNumber,
                            buildResult.Value.Result, cfg.JobPath,
                            buildResult.Value.BuildDuration);
                        if (summary is not null)
                        {
                            var summaryPath = Path.Combine(cfg.RunDir, "ai_summary.md");
                            await File.WriteAllTextAsync(summaryPath, summary);
                            Console.WriteLine($"[AI] Evidence summary saved: {summaryPath}");
                        }
                    }
                }
            }
            catch (Exception aiEx) { Console.WriteLine($"[AI] Evidence summarization skipped: {aiEx.Message}"); }
        }
    }

    /// <summary>
    /// Runs the witness script line by line in a visible SSH terminal.
    /// Builds a runner script with typewriter effect, uploads via SCP,
    /// and runs via ssh in a maximized terminal (same proven approach as papush).
    /// </summary>
    private async Task RunWitnessScriptInTerminalAsync(Settings sshCfg, string localScriptPath)
    {
        var host = sshCfg.LinuxHost ?? "";
        var user = sshCfg.LinuxUser ?? "";
        var keyPath = sshCfg.LinuxKeyPath;

        // Result file paths for capturing exit code and failed command
        var resultId = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var remoteResultFile = $"/tmp/witness_result_{resultId}.txt";

        var runnerText = BuildWitnessRunner(File.ReadAllLines(localScriptPath), remoteResultFile, user, host,
            (double)_nudTypingCharDelay.Value / 1000.0,
            (double)_nudTypingPostPause.Value / 1000.0,
            (double)_nudTypingPostExec.Value / 1000.0);

        // Write runner to a temp file and upload (use LF line endings for Linux)
        var tempRunner = Path.Combine(Path.GetTempPath(), $"witness_runner_{resultId}.sh");
        File.WriteAllText(tempRunner, runnerText.Replace("\r\n", "\n"), new System.Text.UTF8Encoding(false));

        var remoteRunner = $"/tmp/witness_runner_{resultId}.sh";
        try
        {
            var (sc, _, se) = await SshHelper.RunScpAsync(sshCfg, tempRunner, remoteRunner);
            if (sc != 0)
            {
                MessageBox.Show($"Failed to upload witness runner: {se.Trim()}", "Upload Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            await SshHelper.RunSshAsync(sshCfg, $"chmod +x '{remoteRunner}'");

            // Run in a maximized visible terminal — same proven approach as papush
            var sshArgs = $"-o StrictHostKeyChecking=no -o ServerAliveInterval=30 -o ServerAliveCountMax=120 -t";
            if (!string.IsNullOrWhiteSpace(keyPath))
                sshArgs += $" -i \"{keyPath}\"";

            var batFile = Path.Combine(Path.GetTempPath(), $"witness_run_{resultId}.bat");
            File.WriteAllText(batFile, $"@echo off\ncolor 0A\ntitle Witness Script - Step by Step\nssh {sshArgs} {user}@{host} \"bash '{remoteRunner}'\"\n");

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c start /max /wait \"Witness Script\" cmd /c \"{batFile}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            var cmdProc = Process.Start(psi);
            if (cmdProc != null)
                await Task.Run(() => cmdProc.WaitForExit());
            try { File.Delete(batFile); } catch { }

            // Read the result file from remote to check success/failure
            var (rc, resultOutput, _) = await SshHelper.RunSshAsync(sshCfg, $"cat '{remoteResultFile}' 2>/dev/null");
            if (rc == 0 && !string.IsNullOrWhiteSpace(resultOutput))
            {
                var resultLines = resultOutput.Split('\n', StringSplitOptions.TrimEntries);
                var status = resultLines.FirstOrDefault(l => l.StartsWith("STATUS="))?["STATUS=".Length..];
                if (status == "FAILED")
                {
                    var exitCode = resultLines.FirstOrDefault(l => l.StartsWith("EXIT_CODE="))?["EXIT_CODE=".Length..] ?? "?";
                    var lineNum = resultLines.FirstOrDefault(l => l.StartsWith("LINE_NUM="))?["LINE_NUM=".Length..] ?? "?";
                    var failedCmd = resultLines.FirstOrDefault(l => l.StartsWith("FAILED_CMD="))?["FAILED_CMD=".Length..] ?? "(unknown)";

                    // Highlight the failed line in the preview
                    HighlightFailedLine(localScriptPath, lineNum, failedCmd);

                    throw new InvalidOperationException(
                        $"Witness script failed at line {lineNum} (exit code {exitCode}):\n{failedCmd}");
                }
                if (status != "SUCCESS")
                {
                    var lastLine = resultLines.FirstOrDefault(l => l.StartsWith("LINE_NUM="))?["LINE_NUM=".Length..];
                    throw new InvalidOperationException(
                        "Witness script did not complete — terminal was closed or SSH connection lost" +
                        (lastLine is null ? "." : $" (last line reached: {lastLine}).") +
                        "\nSome .sha1 files and the build log may be missing.");
                }
            }
            else
            {
                // Result file missing — script may have crashed or terminal was closed
                throw new InvalidOperationException(
                    "Witness script did not complete — terminal was closed or SSH connection lost.");
            }
        }
        finally
        {
            try { File.Delete(tempRunner); } catch { }
            try { await SshHelper.RunSshAsync(sshCfg, $"rm -f '{remoteRunner}' '{remoteResultFile}'"); } catch { }
        }
    }

    /// <summary>
    /// Builds the bash runner that types and executes each witness-script command. The runner keeps
    /// STATUS/LINE_NUM in <paramref name="resultFile"/> so an interrupted run is never reported as success.
    /// </summary>
    internal static string BuildWitnessRunner(string[] lines, string resultFile, string user, string host,
        double charDelaySec, double postPauseSec, double postExecSec)
    {
        static string Sec(double s) => s.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        var remoteResultFile = resultFile;
        var runnerSb = new System.Text.StringBuilder();
        runnerSb.AppendLine("#!/bin/bash");
        runnerSb.AppendLine("export TERM=xterm");
        runnerSb.AppendLine($"RESULT_FILE='{remoteResultFile}'");
        runnerSb.AppendLine("echo 'STATUS=RUNNING' > \"$RESULT_FILE\"");
        runnerSb.AppendLine("_LINE_NUM=0");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("printf '\\033[1;36m==========================================================='");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("printf '\\033[1;36m  Witness Build - Step-by-Step Execution'");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine($"printf '\\033[1;33m  Host: \\033[1;37m{EscapeBashString(user)}@{EscapeBashString(host)}'");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("printf '\\033[1;33m  Started: \\033[1;37m'$(date)");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("printf '\\033[1;36m===========================================================\\033[0m'");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine($"sleep {Sec(postExecSec)}");
        runnerSb.AppendLine();
        int scriptLineNum = 0;
        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd();
            scriptLineNum++;

            // Skip shebang
            if (line.StartsWith("#!")) continue;

            // Skip pure decorative comment lines (only ═══ or ─── characters)
            if (line.StartsWith("# ══") || line.StartsWith("# ──"))
            {
                // Check if it has actual text content (not just ═ or ─ decoration)
                var content = line.TrimStart('#').Trim().Trim('═', '─', ' ');
                if (string.IsNullOrWhiteSpace(content)) continue; // pure decoration, skip

                // Show section-header comments as banners
                runnerSb.AppendLine("echo ''");
                runnerSb.AppendLine("printf '\\033[1;35m-----------------------------------------------------------\\033[0m'");
                runnerSb.AppendLine("echo ''");
                runnerSb.AppendLine($"printf '\\033[1;35m{EscapeBashString(line)}\\033[0m'");
                runnerSb.AppendLine("echo ''");
                runnerSb.AppendLine("printf '\\033[1;35m-----------------------------------------------------------\\033[0m'");
                runnerSb.AppendLine("echo ''");
                runnerSb.AppendLine("echo ''");
                runnerSb.AppendLine($"sleep {Sec(postExecSec)}");
                continue;
            }

            // Skip other comments and blank lines
            if (line.StartsWith("#") || string.IsNullOrWhiteSpace(line)) continue;

            // Typewriter: display each char slowly, then execute the command
            var escaped = EscapeBashString(line);
            runnerSb.AppendLine($"_LINE_NUM={scriptLineNum}");
            runnerSb.AppendLine($"printf 'STATUS=RUNNING\\nLINE_NUM={scriptLineNum}\\n' > \"$RESULT_FILE\"");
            runnerSb.AppendLine($"printf '\\n\\033[1;32m%s@%s:\\033[1;34m%s\\033[0m\\n' \"$(whoami)\" \"$(hostname)\" \"$(pwd)\"");
            runnerSb.AppendLine($"printf '\\033[1;32m$ \\033[0m'");
            runnerSb.AppendLine($"echo '{escaped}' | while IFS= read -r -n1 c; do printf \"%s\" \"$c\"; sleep {Sec(charDelaySec)}; done");
            runnerSb.AppendLine("echo ''");
            runnerSb.AppendLine($"sleep {Sec(postPauseSec)}");
            runnerSb.AppendLine(line);
            // On failure: write details to result file, show error in terminal, then exit
            runnerSb.AppendLine($"_rc=$?; if [ $_rc -ne 0 ]; then");
            runnerSb.AppendLine($"  echo \"STATUS=FAILED\" > \"$RESULT_FILE\"");
            runnerSb.AppendLine($"  echo \"EXIT_CODE=$_rc\" >> \"$RESULT_FILE\"");
            runnerSb.AppendLine($"  echo \"LINE_NUM=$_LINE_NUM\" >> \"$RESULT_FILE\"");
            runnerSb.AppendLine($"  echo 'FAILED_CMD={escaped}' >> \"$RESULT_FILE\"");
            runnerSb.AppendLine("  echo ''");
            runnerSb.AppendLine("  printf '\\033[1;31m===========================================================\\033[0m'");
            runnerSb.AppendLine("  echo ''");
            runnerSb.AppendLine("  printf '\\033[1;31m  ❌ COMMAND FAILED (exit code '$_rc')\\033[0m'");
            runnerSb.AppendLine("  echo ''");
            runnerSb.AppendLine($"  printf '\\033[1;31m  Line {scriptLineNum}: \\033[1;33m{escaped}\\033[0m'");
            runnerSb.AppendLine("  echo ''");
            runnerSb.AppendLine("  printf '\\033[1;31m===========================================================\\033[0m'");
            runnerSb.AppendLine("  echo ''");
            runnerSb.AppendLine("  echo ''");
            runnerSb.AppendLine("  sleep 10");
            runnerSb.AppendLine("  exit $_rc");
            runnerSb.AppendLine("fi");
            runnerSb.AppendLine($"sleep {Sec(postExecSec)}");
        }

        // Success footer
        runnerSb.AppendLine($"echo 'STATUS=SUCCESS' > \"$RESULT_FILE\"");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("printf '\\033[1;36m===========================================================\\033[0m'");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("printf '\\033[1;32m  ✅ ALL DONE — Finished: \\033[1;37m'$(date)'\\033[0m'");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("printf '\\033[1;36m===========================================================\\033[0m'");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("echo ''");
        runnerSb.AppendLine("sleep 5");
        return runnerSb.ToString().Replace("\r\n", "\n");
    }

    private string GetReleasedArtifactsSetting() =>
        string.Join(";", _txtReleasedArtifacts.Text
            .Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>
    /// Uploads each configured released file to <paramref name="stagedDir"/> on the Linux host
    /// and checks the remote SHA-1 against the local file. Returns (source, file name, sha1).
    /// </summary>
    private static async Task<List<(string Source, string FileName, string Sha1)>> StageReleasedArtifactsAsync(
        Settings cfg, string stagedDir)
    {
        var staged = new List<(string Source, string FileName, string Sha1)>();
        var paths = cfg.ReleasedArtifactPaths;
        if (paths.Count == 0) return staged;

        var dupes = paths.GroupBy(Path.GetFileName, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (dupes.Count > 0)
            throw new InvalidOperationException($"Released artifacts have duplicate file names: {string.Join(", ", dupes)}");

        var (mc, _, me) = await SshHelper.RunSshAsync(cfg, $"rm -rf '{stagedDir}' && mkdir -p '{stagedDir}'");
        if (mc != 0)
            throw new InvalidOperationException($"Could not create {stagedDir} on Linux: {me.Trim()}");

        try
        {
            foreach (var path in paths)
                staged.Add(await StageReleasedArtifactAsync(cfg, stagedDir, path));
            await SshHelper.RunSshAsync(cfg, $"touch '{stagedDir}/.ready'");
        }
        catch (Exception ex)
        {
            // Lets the papush terminal stop waiting and show why.
            var msg = EscapeBashString(ex.Message.ReplaceLineEndings(" "));
            try { await SshHelper.RunSshAsync(cfg, $"echo '{msg}' > '{stagedDir}/.failed'"); } catch { }
            throw;
        }
        return staged;
    }

    private static async Task<(string Source, string FileName, string Sha1)> StageReleasedArtifactAsync(
        Settings cfg, string stagedDir, string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Released artifact not found: {path}", path);

        var name = Path.GetFileName(path);
        string sha1;
        await using (var fs = File.OpenRead(path))
            sha1 = Convert.ToHexString(await System.Security.Cryptography.SHA1.HashDataAsync(fs)).ToLowerInvariant();

        var remotePath = $"{stagedDir}/{name}";
        var (sc, _, se) = await SshHelper.RunScpAsync(cfg, path, remotePath, Math.Max(cfg.ScpTimeoutSeconds, 60) * 1000);
        if (sc != 0)
            throw new InvalidOperationException($"Upload of released artifact {name} failed: {se.Trim()}");

        var (hc, ho, _) = await SshHelper.RunSshAsync(cfg, $"sha1sum '{EscapeBashString(remotePath)}'");
        var remoteSha1 = ho.Trim().Split(' ', 2)[0];
        if (hc != 0 || !remoteSha1.Equals(sha1, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Released artifact {name} SHA-1 mismatch after upload (local {sha1}, remote {remoteSha1}).");

        Console.WriteLine($"> Released artifact staged: {name} ({sha1})");
        return (path, name, sha1);
    }

    /// <summary>
    /// Bash appended to the papush runner: once the papush succeeded, waits for the released
    /// files to be uploaded, then visibly copies each over every same-named file the papush
    /// produced in this run (newer than /tmp/.witness_start, outside WitnessBuild/).
    /// Sets EXIT_CODE and _FAILED_CMD on failure.
    /// </summary>
    internal static string BuildReleasedArtifactsStep(string stagedDir, IEnumerable<string> fileNames,
        double charDelaySec, double postPauseSec, int waitSeconds = 1800)
    {
        static string Sec(double s) => s.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        var staged = EscapeBashString(stagedDir);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("_type() {");
        sb.AppendLine("  printf '\\n\\033[1;32m%s@%s:\\033[1;34m%s\\033[0m\\n' \"$(whoami)\" \"$(hostname)\" \"$(pwd)\"");
        sb.AppendLine("  printf '\\033[1;32m$ \\033[0m'");
        sb.AppendLine($"  printf '%s' \"$1\" | while IFS= read -r -n1 c; do printf '%s' \"$c\"; sleep {Sec(charDelaySec)}; done");
        sb.AppendLine($"  echo ''; sleep {Sec(postPauseSec)}");
        sb.AppendLine("}");
        sb.AppendLine("if [ $EXIT_CODE -eq 0 ]; then");
        sb.AppendLine($"  STAGED='{staged}'");
        sb.AppendLine("  echo ''");
        sb.AppendLine("  printf '\\033[1;35m-----------------------------------------------------------\\033[0m\\n'");
        sb.AppendLine("  printf '\\033[1;35m# ── Released artifacts (copied from the release share) ──\\033[0m\\n'");
        sb.AppendLine("  printf '\\033[1;35m-----------------------------------------------------------\\033[0m\\n'");
        sb.AppendLine($"  for _i in $(seq 1 {waitSeconds}); do");
        sb.AppendLine("    if [ -f \"$STAGED/.ready\" ] || [ -f \"$STAGED/.failed\" ]; then break; fi");
        sb.AppendLine("    [ $_i -eq 1 ] && echo 'Waiting for released artifacts upload to finish...'");
        sb.AppendLine("    sleep 1");
        sb.AppendLine("  done");
        sb.AppendLine("  if [ ! -f \"$STAGED/.ready\" ]; then");
        sb.AppendLine("    cat \"$STAGED/.failed\" 2>/dev/null");
        sb.AppendLine("    EXIT_CODE=97; _FAILED_CMD='released artifacts were not uploaded to '\"$STAGED\"");
        sb.AppendLine("  fi");
        sb.AppendLine("fi");
        sb.AppendLine("if [ $EXIT_CODE -eq 0 ]; then");
        sb.AppendLine("  _type \"cd '$STAGED'\"; cd \"$STAGED\"");
        sb.AppendLine("  _type 'ls -l'; ls -l");
        foreach (var name in fileNames)
        {
            var n = EscapeBashString(name);
            var findCmd = $"find /root -type f -name '{n}' -newer /tmp/.witness_start -not -path '*/WitnessBuild/*'";
            sb.AppendLine($"  _type \"sha1sum '{n}'\"; sha1sum '{n}'");
            sb.AppendLine($"  _type \"{findCmd.Replace("\"", "\\\"")}\"");
            sb.AppendLine($"  _T=$({findCmd} 2>/dev/null); echo \"$_T\"");
            sb.AppendLine("  if [ -z \"$_T\" ]; then");
            sb.AppendLine($"    EXIT_CODE=98; _FAILED_CMD='no papush file named {n} to replace'");
            sb.AppendLine("  else");
            sb.AppendLine("    while IFS= read -r _t; do");
            sb.AppendLine($"      _type \"cp -f '{n}' '$_t'\"");
            sb.AppendLine($"      if ! cp -f '{n}' \"$_t\"; then EXIT_CODE=99; _FAILED_CMD=\"cp -f {n} $_t\"; fi");
            sb.AppendLine("    done <<< \"$_T\"");
            sb.AppendLine("  fi");
        }
        sb.AppendLine("fi");
        return sb.ToString();
    }

    private static string EscapeBashString(string s) =>
        s.Replace("'", "'\\''");

    /// <summary>
    /// Highlights the failed line in the script preview textbox with red background.
    /// </summary>
    private void HighlightFailedLine(string scriptPath, string lineNumStr, string failedCmd)
    {
        try
        {
            if (!File.Exists(scriptPath)) return;
            var content = File.ReadAllText(scriptPath);
            _txtCustomScriptPreview.Text = content;

            if (!int.TryParse(lineNumStr, out var lineNum) || lineNum < 1) return;

            var scriptLines = content.Split('\n');
            if (lineNum > scriptLines.Length) return;

            // Calculate character offset to the failed line
            int charStart = 0;
            for (int i = 0; i < lineNum - 1; i++)
                charStart += scriptLines[i].Length + 1; // +1 for \n

            var lineLen = scriptLines[lineNum - 1].TrimEnd('\r').Length;
            if (lineLen == 0) return;

            _txtCustomScriptPreview.Select(charStart, lineLen);
            _txtCustomScriptPreview.SelectionBackColor = Color.FromArgb(255, 200, 200);
            _txtCustomScriptPreview.SelectionColor = Color.DarkRed;
            _txtCustomScriptPreview.ScrollToCaret();
        }
        catch { /* best-effort highlighting */ }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  File Copy
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// File extensions eligible for copy. Matched case-insensitively.
    /// </summary>
    // ── File copy categories ──
    private sealed class CopyServiceItem
    {
        public string Name { get; set; } = "";
        public string Category { get; set; } = "";  // "Service", "Installer", "BOM", "Media", "Scripts"
        public string RemotePath { get; set; } = "";  // SSH path or local folder path
        public List<string> RemoteFiles { get; set; } = new();
        public bool Selected { get; set; } = true;
        public string DestinationFolder { get; set; } = "";
        public bool IsLocal { get; set; }  // true = local file copy, false = SCP from SSH
    }

    /// <summary>
    /// Stage 1+2: Validates paths, SSHs to the source folder, discovers services/installer/BOM,
    /// and populates the DataGridView for user review.
    /// </summary>
    private async Task DiscoverAndValidateAsync()
    {
        _btnDiscoverServices.Enabled = false;
        _btnStartCopy.Enabled = false;
        _dgvDiscovery.Rows.Clear();
        _discoveredCopyItems.Clear();
        _lblValidateResult.Text = "Validating...";
        _lblValidateResult.ForeColor = Color.Gray;

        try
        {
            var sourcePath = _txtCopySourcePath.Text.Trim();
            var destPath = _txtCopyDestPath.Text.Trim();

            // ── Validate required fields ──
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(sourcePath)) missing.Add("Source Path (select Remote Dest Dir in SSH tab)");
            if (string.IsNullOrWhiteSpace(destPath)) missing.Add("Destination Path");
            if (missing.Count > 0)
            {
                _lblValidateResult.Text = $"✖ Missing: {string.Join(", ", missing)}";
                _lblValidateResult.ForeColor = Color.Red;
                return;
            }

            // ── Validate destination is accessible ──
            if (!Directory.Exists(destPath))
            {
                _lblValidateResult.Text = $"✖ Cannot access destination: {destPath}";
                _lblValidateResult.ForeColor = Color.Red;
                return;
            }
            // Write test
            var testFile = Path.Combine(destPath, $".witness_check_{Guid.NewGuid():N}.tmp");
            try { await File.WriteAllTextAsync(testFile, "check"); File.Delete(testFile); }
            catch (Exception ex) { _lblValidateResult.Text = $"✖ Destination not writable: {ex.Message}"; _lblValidateResult.ForeColor = Color.Red; return; }

            // ── Build SSH config ──
            var host = _txtLinuxHost.Text.Trim();
            var user = _txtLinuxUser.Text.Trim();
            var keyPath = ResolveKeyPath(_txtLinuxKeyPath.Text.Trim());
            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(keyPath))
            {
                _lblValidateResult.Text = "✖ SSH connection not configured (set in SSH tab).";
                _lblValidateResult.ForeColor = Color.Red;
                return;
            }
            var sshCfg = new Settings { LinuxHost = host, LinuxUser = user, LinuxKeyPath = keyPath };

            // ── Discover folders on remote server ──
            _lblCopyStage.Text = "Stage 2 of 3 — Discovering services on remote server...";
            _lblCopyStage.ForeColor = Color.FromArgb(0, 120, 80);
            _lblValidateResult.Text = $"Connecting to {host} and scanning {sourcePath}...";

            // List only the top-level folders directly under sourcePath. Each becomes a
            // grid row the user can include/exclude. We don't filter by name patterns
            // because every papush installer produces a different folder structure.
            var (fc, findOut, _) = await SshHelper.RunSshAsync(sshCfg,
                $"find '{EscapeBashString(sourcePath)}' -mindepth 1 -maxdepth 1 -type d 2>/dev/null | sort");

            if (fc != 0 || string.IsNullOrWhiteSpace(findOut))
            {
                _lblValidateResult.Text = $"✖ No folders found in {sourcePath} on {host}";
                _lblValidateResult.ForeColor = Color.Red;
                return;
            }

            var allFolders = findOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            // Every top-level folder becomes a candidate row. No name-pattern filtering —
            // papush installers vary widely (Service / Installer / BOM / Image / Src / docs / witness …).
            var matchedFolders = new List<string>(allFolders);

            // For each matched folder, determine category and count files
            foreach (var folder in matchedFolders)
            {
                var folderNamePart = Path.GetFileName(folder);
                if (string.IsNullOrWhiteSpace(folderNamePart)) continue;

                // Determine category based on folder name pattern (best-effort).
                // Falls back to "Folder" for arbitrary papush layouts.
                string category;
                var lowerName = folderNamePart.ToLowerInvariant();
                if (lowerName.Contains("installer"))
                    category = "Installer";
                else if (lowerName.Contains("bom"))
                    category = "BOM";
                else if (lowerName.Contains("service") || lowerName.Contains("svc"))
                    category = "Service";
                else if (lowerName == "src" || lowerName.Contains("source"))
                    category = "Src";
                else if (lowerName == "image" || lowerName == "images")
                    category = "Image";
                else if (lowerName == "docs" || lowerName == "doc" || lowerName.Contains("document"))
                    category = "Docs";
                else if (lowerName.Contains("witness"))
                    category = "Witness";
                else
                    category = "Folder";

                // Count files recursively
                var (frc, fileList, _) = await SshHelper.RunSshAsync(sshCfg,
                    $"find '{EscapeBashString(folder)}' -type f 2>/dev/null");

                var files = new List<string>();
                if (frc == 0 && !string.IsNullOrWhiteSpace(fileList))
                    files = fileList.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Where(f => !string.IsNullOrWhiteSpace(f))
                        .ToList();

                if (files.Count == 0) continue;  // skip empty folders

                // Pre-fill destination: destPath\Category\Name
                var defaultDest = Path.Combine(destPath, category, folderNamePart);

                var item = new CopyServiceItem
                {
                    Name = folderNamePart,
                    Category = category,
                    RemotePath = folder,
                    RemoteFiles = files,
                    Selected = true,
                    DestinationFolder = defaultDest
                };
                _discoveredCopyItems.Add(item);
            }

            if (_discoveredCopyItems.Count == 0)
            {
                _lblValidateResult.Text = $"✖ No services found in {sourcePath}";
                _lblValidateResult.ForeColor = Color.Red;
                return;
            }

            // ── Discover local Media & Scripts from latest run ──
            var runsRoot = Path.Combine("C:\\sysdev", "runs");
            if (Directory.Exists(runsRoot))
            {
                var latestRun = Directory.GetDirectories(runsRoot)
                    .OrderByDescending(d => Directory.GetLastWriteTime(d))
                    .FirstOrDefault();

                if (latestRun != null)
                {
                    var runName = Path.GetFileName(latestRun);

                    // Media folder (recordings)
                    var mediaDir = Path.Combine(latestRun, "media");
                    if (Directory.Exists(mediaDir))
                    {
                        var mediaFiles = Directory.GetFiles(mediaDir, "*", SearchOption.AllDirectories).ToList();
                        if (mediaFiles.Count > 0)
                        {
                            _discoveredCopyItems.Add(new CopyServiceItem
                            {
                                Name = $"Media ({runName})",
                                Category = "Media",
                                RemotePath = mediaDir,
                                RemoteFiles = mediaFiles,
                                Selected = true,
                                DestinationFolder = Path.Combine(destPath, "Media", runName),
                                IsLocal = true
                            });
                        }
                    }

                    // Scripts folder (witness scripts)
                    var scriptsDir = Path.Combine(latestRun, "scripts");
                    if (Directory.Exists(scriptsDir))
                    {
                        var scriptFiles = Directory.GetFiles(scriptsDir, "*", SearchOption.AllDirectories).ToList();
                        if (scriptFiles.Count > 0)
                        {
                            _discoveredCopyItems.Add(new CopyServiceItem
                            {
                                Name = $"Scripts ({runName})",
                                Category = "Scripts",
                                RemotePath = scriptsDir,
                                RemoteFiles = scriptFiles,
                                Selected = true,
                                DestinationFolder = Path.Combine(destPath, "Scripts", runName),
                                IsLocal = true
                            });
                        }
                    }

                    // Witness PPTX + manifest + security (evidence files)
                    var evidenceFiles = new List<string>();
                    foreach (var f in new[] { "witness.pptx", "manifest.json" })
                    {
                        var fp = Path.Combine(latestRun, f);
                        if (File.Exists(fp)) evidenceFiles.Add(fp);
                    }
                    var secDir = Path.Combine(latestRun, "security");
                    if (Directory.Exists(secDir))
                        evidenceFiles.AddRange(Directory.GetFiles(secDir, "*", SearchOption.AllDirectories));
                    if (evidenceFiles.Count > 0)
                    {
                        _discoveredCopyItems.Add(new CopyServiceItem
                        {
                            Name = $"Evidence ({runName})",
                            Category = "Evidence",
                            RemotePath = latestRun,
                            RemoteFiles = evidenceFiles,
                            Selected = true,
                            DestinationFolder = Path.Combine(destPath, "Evidence", runName),
                            IsLocal = true
                        });
                    }
                }
            }

            // ── Populate grid ──
            foreach (var item in _discoveredCopyItems)
            {
                var rowIdx = _dgvDiscovery.Rows.Add(item.Selected, item.Name, item.Category, item.RemoteFiles.Count.ToString(), item.RemotePath, item.DestinationFolder);
                _dgvDiscovery.Rows[rowIdx].Tag = item;
            }

            // Count by category
            var serviceCount = _discoveredCopyItems.Count(i => i.Category == "Service");
            var installerCount = _discoveredCopyItems.Count(i => i.Category == "Installer");
            var bomCount = _discoveredCopyItems.Count(i => i.Category == "BOM");
            var mediaCount = _discoveredCopyItems.Count(i => i.Category == "Media");
            var scriptsCount = _discoveredCopyItems.Count(i => i.Category == "Scripts");
            var evidenceCount = _discoveredCopyItems.Count(i => i.Category == "Evidence");
            var totalFiles = _discoveredCopyItems.Sum(i => i.RemoteFiles.Count);

            var parts = new List<string>();
            if (serviceCount > 0) parts.Add($"{serviceCount} Service");
            if (installerCount > 0) parts.Add($"{installerCount} Installer");
            if (bomCount > 0) parts.Add($"{bomCount} BOM");
            if (mediaCount > 0) parts.Add($"{mediaCount} Media");
            if (scriptsCount > 0) parts.Add($"{scriptsCount} Scripts");
            if (evidenceCount > 0) parts.Add($"{evidenceCount} Evidence");

            var summary = $"✔ Found {_discoveredCopyItems.Count} item(s): " +
                $"{string.Join(", ", parts)} " +
                $"({totalFiles} total files)\n" +
                $"   Click [...] per row to change destination folder. Then click Start Copy.";

            _lblValidateResult.Text = summary;
            _lblValidateResult.ForeColor = Color.Green;
            _lblCopyStage.Text = "Stage 2 of 3 — Review discovered services below";
            _lblCopyStage.ForeColor = Color.FromArgb(0, 120, 80);
            _btnStartCopy.Enabled = true;
        }
        catch (Exception ex)
        {
            _lblValidateResult.Text = $"✖ Discovery error: {ex.Message}";
            _lblValidateResult.ForeColor = Color.Red;
        }
        finally
        {
            _btnDiscoverServices.Enabled = true;
        }
    }

    /// <summary>
    /// Stage 3: Copies selected services from SSH server to destination,
    /// organized by category subfolders (Service, Installer, BOM).
    /// </summary>
    private async Task ExecuteFileCopyAsync()
    {
        // Read checkbox state + dest folder from grid
        for (int i = 0; i < _dgvDiscovery.Rows.Count; i++)
        {
            var row = _dgvDiscovery.Rows[i];
            if (row.Tag is CopyServiceItem item)
            {
                item.Selected = row.Cells["Copy"].Value is true;
                item.DestinationFolder = row.Cells["DestFolder"].Value as string ?? item.DestinationFolder;
            }
        }

        var selectedItems = _discoveredCopyItems.Where(i => i.Selected).ToList();
        if (selectedItems.Count == 0)
        {
            _lblCopyStatus.Text = "No items selected for copy.";
            _lblCopyStatus.ForeColor = Color.Orange;
            return;
        }

        // Validate all selected items have a destination folder
        var missingDest = selectedItems.Where(i => string.IsNullOrWhiteSpace(i.DestinationFolder)).ToList();
        if (missingDest.Count > 0)
        {
            _lblCopyStatus.Text = $"✖ {missingDest.Count} item(s) missing destination folder. Click [...] to set.";
            _lblCopyStatus.ForeColor = Color.Red;
            return;
        }

        var totalFiles = selectedItems.Sum(i => i.RemoteFiles.Count);

        // Build confirmation with per-row destinations
        var destLines = string.Join("\n", selectedItems.Select(i => $"  {i.Category}/{i.Name} → {i.DestinationFolder}"));
        var confirmMsg = $"Copy {selectedItems.Count} folder(s) ({totalFiles} files):\n\n{destLines}\n\nProceed?";

        if (MessageBox.Show(confirmMsg, "Confirm Copy", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            _lblCopyStatus.Text = "Cancelled.";
            _lblCopyStatus.ForeColor = Color.Orange;
            return;
        }

        // ── Build SSH config ──
        var host = _txtLinuxHost.Text.Trim();
        var user = _txtLinuxUser.Text.Trim();
        var keyPath = ResolveKeyPath(_txtLinuxKeyPath.Text.Trim());
        var sshCfg = new Settings { LinuxHost = host, LinuxUser = user, LinuxKeyPath = keyPath };

        _btnStartCopy.Enabled = false;
        _btnDiscoverServices.Enabled = false;
        _lblCopyStage.Text = "Stage 3 of 3 — Copying files...";
        _lblCopyStage.ForeColor = Color.FromArgb(0, 120, 80);

        // Create all destination folders
        foreach (var item in selectedItems)
        {
            try { Directory.CreateDirectory(item.DestinationFolder); }
            catch (Exception ex)
            {
                _lblCopyStatus.Text = $"Failed to create folder {item.DestinationFolder}: {ex.Message}";
                _lblCopyStatus.ForeColor = Color.Red;
                _btnStartCopy.Enabled = true;
                _btnDiscoverServices.Enabled = true;
                return;
            }
        }

        _pgCopy.Visible = true;
        _pgCopy.Minimum = 0;
        _pgCopy.Maximum = totalFiles;
        _pgCopy.Value = 0;

        int copied = 0;
        int failed = 0;
        var failedFiles = new List<string>();

        foreach (var item in selectedItems)
        {
            // Each item copies to its own destination folder
            var categoryDir = item.DestinationFolder;
            _lblCopyStatus.Text = $"Copying {item.Category}/{item.Name} ({item.RemoteFiles.Count} files)...";

            if (item.IsLocal)
            {
                // Local file copy (Media, Scripts, Evidence) — one file at a time.
                foreach (var localFile in item.RemoteFiles)
                {
                    string relativePath = localFile.StartsWith(item.RemotePath, StringComparison.Ordinal)
                        ? localFile[item.RemotePath.Length..].TrimStart('/', '\\')
                        : Path.GetFileName(localFile);
                    var destFile = Path.Combine(categoryDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
                    var destDir = Path.GetDirectoryName(destFile)!;
                    try
                    {
                        if (!Directory.Exists(destDir)) Directory.CreateDirectory(destDir);
                        File.Copy(localFile, destFile, overwrite: true);
                        copied++;
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        failedFiles.Add($"{item.Category}/{item.Name}/{relativePath} — {ex.Message}");
                    }
                    _pgCopy.Value = Math.Min(copied + failed, _pgCopy.Maximum);
                    _lblCopyStatus.Text = $"Copying {copied + failed} / {totalFiles}... ({item.Category}/{item.Name})";
                }
            }
            else
            {
                // Remote folder — bulk recursive SCP. This preserves the entire subtree
                // (Image/, Src/, Witness/, docs/, etc.) in a single transfer rather than
                // hundreds of fragile per-file SCP processes.
                //
                // scp -r SRC/ DEST_PARENT  copies SRC into DEST_PARENT/<basename(SRC)>.
                // We want files placed *inside* item.DestinationFolder, so we point SCP
                // at the parent of the destination and let it recreate the folder.
                var destParent = Path.GetDirectoryName(categoryDir.TrimEnd('\\', '/'))!;
                var destLeaf = Path.GetFileName(categoryDir.TrimEnd('\\', '/'));
                try
                {
                    if (!Directory.Exists(destParent)) Directory.CreateDirectory(destParent);
                    // If the destination already exists with a different name, scp -r would nest;
                    // remove existing leaf so the copy lands cleanly.
                    var landed = Path.Combine(destParent, Path.GetFileName(item.RemotePath.TrimEnd('/')));
                    var timeoutMs = (int)_nudScpTimeout.Value * 1000;
                    var (rc, _, scpErr) = await SshHelper.RunScpRecursiveDownloadAsync(
                        sshCfg, item.RemotePath.TrimEnd('/'), destParent, timeoutMs);

                    if (rc != 0)
                    {
                        failed += item.RemoteFiles.Count;
                        failedFiles.Add($"{item.Category}/{item.Name} — scp -r exit {rc}: {scpErr?.Trim()}");
                    }
                    else
                    {
                        // Rename the dropped folder to the user-chosen leaf name if different.
                        if (!string.Equals(landed, categoryDir, StringComparison.OrdinalIgnoreCase) &&
                            Directory.Exists(landed))
                        {
                            if (Directory.Exists(categoryDir)) Directory.Delete(categoryDir, recursive: true);
                            Directory.Move(landed, categoryDir);
                        }
                        copied += item.RemoteFiles.Count;
                    }
                }
                catch (Exception ex)
                {
                    failed += item.RemoteFiles.Count;
                    failedFiles.Add($"{item.Category}/{item.Name} — {ex.Message}");
                }

                _pgCopy.Value = Math.Min(copied + failed, _pgCopy.Maximum);
                _lblCopyStatus.Text = $"Copied {copied + failed} / {totalFiles}... ({item.Category}/{item.Name})";
            }
        }

        // ── Summary ──
        if (failed == 0)
        {
            _lblCopyStatus.Text = $"✔ Done — {copied} file(s) copied successfully";
            _lblCopyStatus.ForeColor = Color.Green;
            _lblCopyStage.Text = "✔ Complete — All files copied successfully";
            _lblCopyStage.ForeColor = Color.Green;
            var destSummary = string.Join("\n", selectedItems.Select(i => $"  {i.Name} → {i.DestinationFolder}"));
            MessageBox.Show($"Copy complete — {copied} file(s) from {host}:\n\n{destSummary}",
                "Copy Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else
        {
            _lblCopyStatus.Text = $"Done — {copied} copied, {failed} failed.";
            _lblCopyStatus.ForeColor = Color.Orange;
            _lblCopyStage.Text = $"⚠ Complete — {copied} copied, {failed} failed";
            _lblCopyStage.ForeColor = Color.Orange;
            MessageBox.Show(
                $"Completed with {failed} error(s):\n" +
                string.Join("\n", failedFiles.Take(20).Select(f => $"  • {f}")) +
                (failedFiles.Count > 20 ? $"\n  ...and {failedFiles.Count - 20} more" : ""),
                "Copy Completed With Errors", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // Reset
        _btnStartCopy.Enabled = false;
        _btnDiscoverServices.Enabled = true;
        _lblCopyStage.Text = "Stage 1 of 3 — Configure source & destination";
        _lblCopyStage.ForeColor = Color.FromArgb(0, 120, 212);
        _lblValidateResult.Text = "";
        _dgvDiscovery.Rows.Clear();
        _discoveredCopyItems.Clear();
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Panel helpers
    // ══════════════════════════════════════════════════════════════════════

    private static TableLayoutPanel CreatePanel() => new()
    {
        Dock = DockStyle.Fill,
        Padding = new Padding(12),
        AutoScroll = true,
        ColumnCount = 2,
        ColumnStyles = { new ColumnStyle(SizeType.Absolute, 170), new ColumnStyle(SizeType.Percent, 100) }
    };

    /// <summary>
    /// Hosts an auto-sizing table in a scrolling panel. TableLayoutPanel's own AutoScroll
    /// under-measures its last rows, leaving the bottom controls unreachable on small screens.
    /// </summary>
    private static Panel WrapInScrollPanel(TableLayoutPanel table)
    {
        table.AutoScroll = false;
        table.Dock = DockStyle.Top;
        table.AutoSize = true;
        table.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var host = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        host.Controls.Add(table);
        return host;
    }

    private static void AddSectionHeader(TableLayoutPanel panel, string text, ref int row)
    {
        var lbl = new Label { Text = text, Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = Color.FromArgb(0, 90, 158), AutoSize = true, Padding = new Padding(0, 10, 0, 4) };
        panel.SetColumnSpan(lbl, 2); panel.Controls.Add(lbl, 0, row++);
    }

    private static void AddField(TableLayoutPanel panel, string label, Control control, ref int row)
    {
        var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) };
        control.Dock = DockStyle.Fill;
        panel.Controls.Add(lbl, 0, row); panel.Controls.Add(control, 1, row); row++;
    }

    private static void AddFieldWithHint(TableLayoutPanel panel, string label, Control control, string hint, ref int row)
    {
        AddField(panel, label, control, ref row);
        var hintLbl = new Label { Text = hint, AutoSize = true, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8f), Padding = new Padding(0, 0, 0, 2) };
        panel.SetColumnSpan(hintLbl, 2); panel.Controls.Add(hintLbl, 0, row++);
    }


    // ══════════════════════════════════════════════════════════════════════
    //  Load / Save
    // ══════════════════════════════════════════════════════════════════════

    private void LoadFromSettings(Settings cfg)
    {
        _txtJenkinsUrl.Text = cfg.JenkinsUrl; _txtJenkinsUser.Text = cfg.JenkinsUser; _txtJenkinsToken.Text = cfg.JenkinsToken;
        _txtBuildTimeout.Text = cfg.BuildTimeoutSeconds.ToString(); _txtSysdevDir.Text = cfg.SysdevBase;
        _chkDeleteFailedBuilds.Checked = cfg.DeleteFailedBuilds;
        var (basePath, branch) = Settings.SplitJobPath(cfg.JobPath);
        _isFilteringJobs = true;
        if (!string.IsNullOrWhiteSpace(basePath))
        {
            // DropDownList ignores Text that isn't an item, so add the saved repo before selecting it.
            var jobIdx = _cmbJobPath.FindStringExact(basePath);
            _cmbJobPath.SelectedIndex = jobIdx >= 0 ? jobIdx : _cmbJobPath.Items.Add(basePath);
        }
        _isFilteringJobs = false;
        if (!string.IsNullOrWhiteSpace(branch)) _cmbBranch.Text = branch;
        SelectServiceBranch(cfg.ServiceBranch);
        _txtServiceOverrides.Text = cfg.ServiceOverrides.Replace(";", Environment.NewLine);
        _savedJobParameters = new Dictionary<string, string>(cfg.JobParameters, StringComparer.Ordinal);
        UpdateServiceBranchHint();
        if (string.IsNullOrWhiteSpace(cfg.WitnessTitle) || cfg.WitnessTitle == "Witness Build") UpdatePptTitleFromRepo();
        else _txtWitnessTitle.Text = cfg.WitnessTitle;
        if (string.IsNullOrWhiteSpace(cfg.Slide1Title)) UpdatePptTitleFromRepo();
        else _txtSlide1Title.Text = cfg.Slide1Title;
        _txtSlide1Subtitle.Text = cfg.Slide1Subtitle; _txtSlide2Title.Text = cfg.Slide2Title;
        _txtSlide2Subtitle.Text = cfg.Slide2Subtitle; _txtSlide3Title.Text = cfg.Slide3Title;
        _txtSlide3Subtitle.Text = cfg.Slide3Subtitle;
        _txtLinuxHost.Text = cfg.LinuxHost ?? ""; _txtLinuxUser.Text = cfg.LinuxUser ?? "";
        _txtLinuxKeyPath.Text = cfg.LinuxKeyPath ?? ""; _txtLinuxDestDir.Text = cfg.LinuxDestDir ?? "";
        _txtReleasedArtifacts.Text = string.Join(Environment.NewLine, cfg.ReleasedArtifactPaths);

        // Timing & Timeout fields
        _nudSshTimeout.Value = Math.Clamp(cfg.SshTimeoutSeconds, (int)_nudSshTimeout.Minimum, (int)_nudSshTimeout.Maximum);
        _nudScpTimeout.Value = Math.Clamp(cfg.ScpTimeoutSeconds, (int)_nudScpTimeout.Minimum, (int)_nudScpTimeout.Maximum);
        _nudJenkinsHttpTimeout.Value = Math.Clamp(cfg.JenkinsHttpTimeoutSeconds, (int)_nudJenkinsHttpTimeout.Minimum, (int)_nudJenkinsHttpTimeout.Maximum);
        _nudJenkinsPollInterval.Value = Math.Clamp(cfg.JenkinsPollIntervalSeconds, (int)_nudJenkinsPollInterval.Minimum, (int)_nudJenkinsPollInterval.Maximum);
        _nudFfmpegFramerate.Value = Math.Clamp(cfg.FfmpegFramerate, (int)_nudFfmpegFramerate.Minimum, (int)_nudFfmpegFramerate.Maximum);
        _nudFfmpegStopTimeout.Value = Math.Clamp(cfg.FfmpegStopTimeoutSeconds, (int)_nudFfmpegStopTimeout.Minimum, (int)_nudFfmpegStopTimeout.Maximum);
        _nudRecordingDelay.Value = Math.Clamp(cfg.RecordingDelayMs, (int)_nudRecordingDelay.Minimum, (int)_nudRecordingDelay.Maximum);
        _nudSlideHold.Value = Math.Clamp(cfg.SlideHoldSeconds, (int)_nudSlideHold.Minimum, (int)_nudSlideHold.Maximum);
        _nudTypingCharDelay.Value = Math.Clamp(cfg.LinuxTypingDelayMs, (int)_nudTypingCharDelay.Minimum, (int)_nudTypingCharDelay.Maximum);
        _nudTypingPostPause.Value = Math.Clamp(cfg.LinuxCommandPauseMs, (int)_nudTypingPostPause.Minimum, (int)_nudTypingPostPause.Maximum);
        _nudTypingPostExec.Value = Math.Clamp(cfg.LinuxPostExecPauseMs, (int)_nudTypingPostExec.Minimum, (int)_nudTypingPostExec.Maximum);

        // AI fields
        _cmbAiProvider.SelectedItem = cfg.AiProvider;
        if (_cmbAiProvider.SelectedIndex < 0) _cmbAiProvider.SelectedIndex = 0;
        _txtAiEndpoint.Text = cfg.AiEndpoint;
        _txtAiModel.Text = cfg.AiModel;
        _txtAiApiKey.Text = cfg.AiApiKey;
        _nudAiTimeout.Value = Math.Clamp(cfg.AiTimeoutSeconds, (int)_nudAiTimeout.Minimum, (int)_nudAiTimeout.Maximum);
        _txtAwsRegion.Text = cfg.AwsRegion;
        _txtAwsAccessKey.Text = cfg.AwsAccessKey;
        _txtAwsSecretKey.Text = cfg.AwsSecretKey;

        // PPT Design fields
        _cmbPptFontFamily.SelectedItem = cfg.PptFontFamily;
        if (_cmbPptFontFamily.SelectedIndex < 0) { _cmbPptFontFamily.Items.Add(cfg.PptFontFamily); _cmbPptFontFamily.SelectedItem = cfg.PptFontFamily; }
        _nudPptFontSize.Value = Math.Clamp(cfg.PptFontSize, (int)_nudPptFontSize.Minimum, (int)_nudPptFontSize.Maximum);
        _btnPptAccentColor.BackColor = HexToColor(cfg.PptAccentColor);
        _btnPptBgColor.BackColor = HexToColor(cfg.PptBackgroundColor);
        _btnPptTextColor.BackColor = HexToColor(cfg.PptTextColor);
        UpdatePptPreview();
    }

    private void SaveToFile(bool showConfirmation = false)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_txtJenkinsToken.Text) && File.Exists(_appsettingsPath))
            { try { using var doc = JsonDocument.Parse(File.ReadAllText(_appsettingsPath)); if (doc.RootElement.TryGetProperty("Jenkins", out var j) && j.TryGetProperty("ApiToken", out var e) && !string.IsNullOrWhiteSpace(e.GetString())) { if (MessageBox.Show("Keep existing API Token?", "Keep?", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) _txtJenkinsToken.Text = e.GetString(); } } catch { } }

            // Preserve LinuxScript section from existing appsettings.json
            // (these fields have no UI textboxes but are critical for service discovery)
            object? linuxScript = null;
            if (File.Exists(_appsettingsPath))
            {
                try
                {
                    using var existing = JsonDocument.Parse(File.ReadAllText(_appsettingsPath));
                    if (existing.RootElement.TryGetProperty("LinuxScript", out var ls))
                        linuxScript = JsonSerializer.Deserialize<Dictionary<string, object>>(ls.GetRawText());
                }
                catch { }
            }

            var dict = new Dictionary<string, object>
            {
                ["Jenkins"] = new { Url = _txtJenkinsUrl.Text.Trim(), User = _txtJenkinsUser.Text.Trim(), ApiToken = _txtJenkinsToken.Text.Trim(), Job = GetFullJobPath(), JobBranch = _cmbBranch.Text.Trim(), ServiceBranch = GetSelectedServiceBranch(), ServiceOverrides = _txtServiceOverrides.Text.Trim(), Parameters = GetJobParameterValues(), DeleteFailedBuilds = _chkDeleteFailedBuilds.Checked, BuildTimeoutSeconds = int.TryParse(_txtBuildTimeout.Text, out var t) ? t : 7200 },
                ["SysdevDir"] = _txtSysdevDir.Text.Trim(),
                ["WitnessTitle"] = _txtWitnessTitle.Text.Trim(),
                ["Slides"] = new { Slide1Title = _txtSlide1Title.Text.Trim(), Slide1Subtitle = _txtSlide1Subtitle.Text.Trim(), Slide2Title = _txtSlide2Title.Text.Trim(), Slide2Subtitle = _txtSlide2Subtitle.Text.Trim(), Slide3Title = _txtSlide3Title.Text.Trim(), Slide3Subtitle = _txtSlide3Subtitle.Text.Trim() },
                ["Ssh"] = new { Path = "ssh", ScpPath = "scp" },
                ["Linux"] = new { Host = _txtLinuxHost.Text.Trim(), User = _txtLinuxUser.Text.Trim(), KeyPath = _txtLinuxKeyPath.Text.Trim(), DestDir = _txtLinuxDestDir.Text.Trim(), ReleasedArtifacts = GetReleasedArtifactsSetting() },
                ["Timings"] = new { SshTimeoutSeconds = (int)_nudSshTimeout.Value, ScpTimeoutSeconds = (int)_nudScpTimeout.Value, JenkinsHttpTimeoutSeconds = (int)_nudJenkinsHttpTimeout.Value, JenkinsPollIntervalSeconds = (int)_nudJenkinsPollInterval.Value, FfmpegFramerate = (int)_nudFfmpegFramerate.Value, FfmpegStopTimeoutSeconds = (int)_nudFfmpegStopTimeout.Value, RecordingDelayMs = (int)_nudRecordingDelay.Value, SlideHoldSeconds = (int)_nudSlideHold.Value }
            };
            if (linuxScript != null)
                dict["LinuxScript"] = linuxScript;

            // Merge typewriter settings into LinuxScript
            var lsDict = linuxScript as Dictionary<string, object> ?? new Dictionary<string, object>();
            lsDict["TypingDelayMs"] = (int)_nudTypingCharDelay.Value;
            lsDict["CommandPauseMs"] = (int)_nudTypingPostPause.Value;
            lsDict["PostExecPauseMs"] = (int)_nudTypingPostExec.Value;
            dict["LinuxScript"] = lsDict;

            // AI settings
            dict["Ai"] = new
            {
                Provider = _cmbAiProvider.Text ?? "None",
                Endpoint = _txtAiEndpoint.Text.Trim(),
                Model = _txtAiModel.Text.Trim(),
                ApiKey = _txtAiApiKey.Text.Trim(),
                TimeoutSeconds = (int)_nudAiTimeout.Value,
                AwsRegion = _txtAwsRegion.Text.Trim(),
                AwsAccessKey = _txtAwsAccessKey.Text.Trim(),
                AwsSecretKey = _txtAwsSecretKey.Text.Trim()
            };

            // PPT Design settings
            dict["PptDesign"] = new
            {
                FontFamily = _cmbPptFontFamily.Text ?? "Segoe UI",
                FontSize = (int)_nudPptFontSize.Value,
                AccentColor = ColorToHex(_btnPptAccentColor.BackColor),
                BackgroundColor = ColorToHex(_btnPptBgColor.BackColor),
                TextColor = ColorToHex(_btnPptTextColor.BackColor)
            };

            File.WriteAllText(_appsettingsPath, JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true }));
            if (showConfirmation) MessageBox.Show("Settings saved.", "Saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { MessageBox.Show($"Failed: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    public Settings ToSettings() => new()
    {
        JenkinsUrl = _txtJenkinsUrl.Text.Trim().TrimEnd('/'),
        JenkinsUser = _txtJenkinsUser.Text.Trim(),
        JenkinsToken = _txtJenkinsToken.Text.Trim(),
        JobPath = GetFullJobPath(),
        JobBranch = _cmbBranch.Text.Trim(),
        ServiceBranch = GetSelectedServiceBranch(),
        ServiceOverrides = _txtServiceOverrides.Text.Trim(),
        JobParameters = GetJobParameterValues(),
        DeleteFailedBuilds = _chkDeleteFailedBuilds.Checked,
        SysdevBase = _txtSysdevDir.Text.Trim(),
        WitnessTitle = _txtWitnessTitle.Text.Trim(),
        BuildTimeoutSeconds = int.TryParse(_txtBuildTimeout.Text, out var t) ? t : 7200,
        Slide1Title = _txtSlide1Title.Text.Trim(),
        Slide1Subtitle = _txtSlide1Subtitle.Text.Trim(),
        Slide2Title = _txtSlide2Title.Text.Trim(),
        Slide2Subtitle = _txtSlide2Subtitle.Text.Trim(),
        Slide3Title = _txtSlide3Title.Text.Trim(),
        Slide3Subtitle = _txtSlide3Subtitle.Text.Trim(),
        LinuxHost = NullIfEmpty(_txtLinuxHost.Text),
        LinuxUser = NullIfEmpty(_txtLinuxUser.Text),
        LinuxKeyPath = NullIfEmpty(_txtLinuxKeyPath.Text),
        LinuxDestDir = NullIfEmpty(_txtLinuxDestDir.Text),
        ReleasedArtifacts = GetReleasedArtifactsSetting(),
        // Timing & Timeouts
        SshTimeoutSeconds = (int)_nudSshTimeout.Value,
        ScpTimeoutSeconds = (int)_nudScpTimeout.Value,
        JenkinsHttpTimeoutSeconds = (int)_nudJenkinsHttpTimeout.Value,
        JenkinsPollIntervalSeconds = (int)_nudJenkinsPollInterval.Value,
        FfmpegFramerate = (int)_nudFfmpegFramerate.Value,
        FfmpegStopTimeoutSeconds = (int)_nudFfmpegStopTimeout.Value,
        RecordingDelayMs = (int)_nudRecordingDelay.Value,
        SlideHoldSeconds = (int)_nudSlideHold.Value,
        LinuxTypingDelayMs = (int)_nudTypingCharDelay.Value,
        LinuxCommandPauseMs = (int)_nudTypingPostPause.Value,
        LinuxPostExecPauseMs = (int)_nudTypingPostExec.Value,
        // AI
        AiProvider = _cmbAiProvider.Text ?? "None",
        AiEndpoint = _txtAiEndpoint.Text.Trim(),
        AiModel = _txtAiModel.Text.Trim(),
        AiApiKey = _txtAiApiKey.Text.Trim(),
        AiTimeoutSeconds = (int)_nudAiTimeout.Value,
        AwsRegion = _txtAwsRegion.Text.Trim(),
        AwsAccessKey = _txtAwsAccessKey.Text.Trim(),
        AwsSecretKey = _txtAwsSecretKey.Text.Trim(),
        // PPT Design
        PptFontFamily = _cmbPptFontFamily.Text ?? "Segoe UI",
        PptFontSize = (int)_nudPptFontSize.Value,
        PptAccentColor = ColorToHex(_btnPptAccentColor.BackColor),
        PptBackgroundColor = ColorToHex(_btnPptBgColor.BackColor),
        PptTextColor = ColorToHex(_btnPptTextColor.BackColor)
    };

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>
    /// Returns the given key path if non-empty, otherwise auto-detects from ~/.ssh/.
    /// </summary>
    private static string? ResolveKeyPath(string? keyPath)
    {
        if (!string.IsNullOrWhiteSpace(keyPath) && File.Exists(keyPath))
            return keyPath;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var name in new[] { "id_ed25519", "id_rsa", "id_ecdsa" })
        {
            var path = Path.Combine(home, ".ssh", name);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  SSH Test
    // ══════════════════════════════════════════════════════════════════════

    private async Task TestSshConnectionAsync()
    {
        var host = _txtLinuxHost.Text.Trim();
        var user = _txtLinuxUser.Text.Trim();
        var keyPath = ResolveKeyPath(_txtLinuxKeyPath.Text.Trim());
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user))
        {
            _lblSshTestResult.Text = "⚠ Host and User are required.";
            _lblSshTestResult.ForeColor = Color.Orange;
            return;
        }
        _lblSshTestResult.Text = "⏳ Connecting...";
        _lblSshTestResult.ForeColor = Color.Gray;
        _btnTestSsh.Enabled = false;
        try
        {
            var cfg = BuildSshSettings();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var (code, stdout, stderr) = await SshHelper.RunSshAsync(cfg, "echo OK && uname -sr && uptime -p");
            sw.Stop();
            if (code == 0 && stdout.Contains("OK"))
            {
                var lines = stdout.Trim().Split('\n');
                var os = lines.Length > 1 ? lines[1].Trim() : "?";
                var up = lines.Length > 2 ? lines[2].Trim() : "";
                _lblSshTestResult.Text = $"✔ Connected in {sw.ElapsedMilliseconds}ms — {os}  {up}";
                _lblSshTestResult.ForeColor = Color.Green;
            }
            else
            {
                _lblSshTestResult.Text = $"✖ Failed (exit {code}): {stderr.Trim().Split('\n').FirstOrDefault()}";
                _lblSshTestResult.ForeColor = Color.Red;
            }
        }
        catch (Exception ex)
        {
            _lblSshTestResult.Text = $"✖ {ex.Message}";
            _lblSshTestResult.ForeColor = Color.Red;
        }
        finally { _btnTestSsh.Enabled = true; }
    }

    /// <summary>
    /// Fetches directory listing from the Linux host's /root/ and populates the DestDir dropdown.
    /// </summary>
    private async Task FetchRemoteDirsAsync()
    {
        var host = _txtLinuxHost.Text.Trim();
        var user = _txtLinuxUser.Text.Trim();
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user))
        {
            _lblSshTestResult.Text = "⚠ Host and User are required to fetch folders.";
            _lblSshTestResult.ForeColor = Color.Orange;
            return;
        }

        _btnFetchDirs.Enabled = false;
        _lblSshTestResult.Text = "⏳ Fetching directories...";
        _lblSshTestResult.ForeColor = Color.Gray;

        try
        {
            var cfg = BuildSshSettings();
            var (code, stdout, stderr) = await SshHelper.RunSshAsync(cfg,
                "find /root -maxdepth 2 -mindepth 1 -type d 2>/dev/null | sort");

            if (code != 0 || string.IsNullOrWhiteSpace(stdout))
            {
                _lblSshTestResult.Text = $"✖ Failed to list directories: {stderr.Trim().Split('\n').FirstOrDefault()}";
                _lblSshTestResult.ForeColor = Color.Red;
                return;
            }

            var dirs = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(d => !d.StartsWith("/root/."))  // skip hidden dirs
                .ToArray();

            var prev = _txtLinuxDestDir.Text;
            _txtLinuxDestDir.Items.Clear();
            foreach (var dir in dirs)
                _txtLinuxDestDir.Items.Add(dir);

            if (!string.IsNullOrWhiteSpace(prev))
                _txtLinuxDestDir.Text = prev;
            else if (dirs.Length > 0)
                _txtLinuxDestDir.SelectedIndex = 0;

            _lblSshTestResult.Text = $"✔ Found {dirs.Length} folder(s) on {host}";
            _lblSshTestResult.ForeColor = Color.Green;
        }
        catch (Exception ex)
        {
            _lblSshTestResult.Text = $"✖ {ex.Message}";
            _lblSshTestResult.ForeColor = Color.Red;
        }
        finally { _btnFetchDirs.Enabled = true; }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  AI Connection Test
    // ══════════════════════════════════════════════════════════════════════

    private async Task TestAiConnectionAsync()
    {
        if (_cmbAiProvider.Text == "None")
        {
            _lblAiTestResult.Text = "⚠ Select an AI provider first.";
            _lblAiTestResult.ForeColor = Color.Orange;
            return;
        }

        var provider = _cmbAiProvider.Text;
        var needsApiKey = provider is "OpenAI" or "AzureOpenAI" or "GitHubCopilot";
        var needsAwsKeys = provider == "AwsBedrock";

        if (needsApiKey && string.IsNullOrWhiteSpace(_txtAiApiKey.Text))
        {
            if (provider == "GitHubCopilot")
                _lblAiTestResult.Text = "⚠ GitHub PAT required. Go to github.com → Settings → Developer settings → Personal access tokens → Tokens (classic) → Generate new token → select NO scopes → Generate. Just paste the token here.";
            else
                _lblAiTestResult.Text = $"⚠ API Key is required for {provider}.";
            _lblAiTestResult.ForeColor = Color.Orange;
            return;
        }
        if (needsAwsKeys && (string.IsNullOrWhiteSpace(_txtAwsAccessKey.Text) || string.IsNullOrWhiteSpace(_txtAwsSecretKey.Text)))
        {
            _lblAiTestResult.Text = "⚠ AWS Access Key and Secret Key are required for Bedrock.";
            _lblAiTestResult.ForeColor = Color.Orange;
            return;
        }

        _btnTestAi.Enabled = false;
        _lblAiTestResult.Text = "⏳ Testing AI connection...";
        _lblAiTestResult.ForeColor = Color.Gray;

        try
        {
            var cfg = ToSettings();
            using var ai = new AiService(cfg.BuildAiConfig());
            var sw = Stopwatch.StartNew();
            var response = await ai.ChatAsync("You are a helpful assistant.", "Reply with exactly: OK");
            sw.Stop();

            if (response is not null)
            {
                _lblAiTestResult.Text = $"✔ AI connected ({_cmbAiProvider.Text} / {_txtAiModel.Text}) — {sw.ElapsedMilliseconds}ms — Response: {response.Trim()[..Math.Min(response.Trim().Length, 80)]}";
                _lblAiTestResult.ForeColor = Color.Green;
            }
            else
            {
                var detail = string.IsNullOrWhiteSpace(ai.LastError) ? "Check endpoint, model, and API key." : ai.LastError;
                _lblAiTestResult.Text = $"✖ AI returned no response — {detail}";
                _lblAiTestResult.ForeColor = Color.Red;
            }
        }
        catch (HttpRequestException httpEx)
        {
            _lblAiTestResult.Text = $"✖ Connection failed: {httpEx.Message}. Check that the endpoint is reachable.";
            _lblAiTestResult.ForeColor = Color.Red;
        }
        catch (TaskCanceledException)
        {
            _lblAiTestResult.Text = $"✖ Request timed out after {_nudAiTimeout.Value}s. The AI endpoint may be unreachable or slow.";
            _lblAiTestResult.ForeColor = Color.Red;
        }
        catch (Exception ex)
        {
            _lblAiTestResult.Text = $"✖ AI test failed: {ex.Message}";
            _lblAiTestResult.ForeColor = Color.Red;
        }
        finally { _btnTestAi.Enabled = true; }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  PPT Design helpers
    // ══════════════════════════════════════════════════════════════════════

    private static readonly Dictionary<string, (Color bg, Color title, Color subtitle)> _slideThemes = new()
    {
        ["Dark Navy"]     = (Color.FromArgb(32, 32, 48),   Color.White,                    Color.FromArgb(180, 180, 200)),
        ["Midnight"]      = (Color.FromArgb(15, 15, 30),   Color.FromArgb(200, 200, 255),  Color.FromArgb(140, 140, 180)),
        ["Charcoal"]      = (Color.FromArgb(50, 50, 55),   Color.White,                    Color.FromArgb(190, 190, 190)),
        ["Ocean Blue"]    = (Color.FromArgb(10, 50, 90),   Color.FromArgb(180, 220, 255),  Color.FromArgb(140, 180, 210)),
        ["Forest Green"]  = (Color.FromArgb(15, 50, 30),   Color.FromArgb(180, 240, 200),  Color.FromArgb(140, 190, 160)),
        ["Burgundy"]      = (Color.FromArgb(60, 15, 25),   Color.FromArgb(255, 200, 200),  Color.FromArgb(200, 160, 160)),
        ["Slate"]         = (Color.FromArgb(55, 60, 70),   Color.FromArgb(230, 240, 250),  Color.FromArgb(170, 180, 190)),
        ["Light"]         = (Color.FromArgb(240, 240, 245), Color.FromArgb(30, 30, 60),    Color.FromArgb(80, 80, 100)),
        ["Classic White"] = (Color.White,                   Color.FromArgb(0, 50, 120),     Color.FromArgb(80, 80, 80))
    };

    private bool _suppressThemeChange;

    private void ApplySlideThemePreset()
    {
        if (_suppressThemeChange) return;
        var name = _cmbPptSlideTheme.Text;
        if (!_slideThemes.TryGetValue(name, out var t)) return;
        _btnPptBgColor.BackColor = t.bg;
        _btnPptAccentColor.BackColor = t.title;
        _btnPptTextColor.BackColor = t.subtitle;
        UpdatePptPreview();
    }

    private void PickPptColor(Button btn)
    {
        using var cd = new ColorDialog { Color = btn.BackColor, FullOpen = true };
        if (cd.ShowDialog() == DialogResult.OK)
        {
            btn.BackColor = cd.Color;
            _suppressThemeChange = true;
            _cmbPptSlideTheme.SelectedItem = "Custom";
            _suppressThemeChange = false;
            UpdatePptPreview();
        }
    }

    private void UpdatePptPreview()
    {
        _pnlPptPreview.BackColor = _btnPptBgColor.BackColor;
        _pnlPptPreview.Controls.Clear();

        var font = _cmbPptFontFamily.Text ?? "Segoe UI";

        var titleLbl = new Label
        {
            Text = "Witness Build Title", AutoSize = true,
            Location = new Point(20, 10),
            ForeColor = _btnPptAccentColor.BackColor,
            BackColor = Color.Transparent,
            Font = new Font(font, 16f, FontStyle.Bold)
        };

        var subtitleLbl = new Label
        {
            Text = "Run: 2026-04-22  •  Job: MyProject/main", AutoSize = true,
            Location = new Point(20, 42),
            ForeColor = _btnPptTextColor.BackColor,
            BackColor = Color.Transparent,
            Font = new Font(font, 9f)
        };

        var divider = new Panel
        {
            Location = new Point(20, 65), Size = new Size(380, 2),
            BackColor = _btnPptAccentColor.BackColor
        };

        _pnlPptPreview.Controls.AddRange(new Control[] { titleLbl, subtitleLbl, divider });
    }

    private static string ColorToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    private static Color HexToColor(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length != 6) return Color.White;
        return Color.FromArgb(
            Convert.ToInt32(hex[..2], 16),
            Convert.ToInt32(hex[2..4], 16),
            Convert.ToInt32(hex[4..6], 16));
    }

    private void ShowApiKeyGuide()
    {
        var provider = _cmbAiProvider.Text;
        var guide = provider switch
        {
            "GitHubCopilot" =>
                "╔═══════════════════════════════════════════════════════════╗\n" +
                "║         GitHub Copilot — API Key Setup Guide             ║\n" +
                "╚═══════════════════════════════════════════════════════════╝\n\n" +
                "1. Go to: https://github.com/settings/tokens\n" +
                "2. Click 'Generate new token' → 'Generate new token (classic)'\n" +
                "3. Give it a name (e.g., 'WitnessBuild AI')\n" +
                "4. Expiration: choose 90 days or No expiration\n" +
                "5. Scopes: ⚠ Do NOT select any scopes (zero scopes needed)\n" +
                "6. Click 'Generate token'\n" +
                "7. Copy the token (starts with 'ghp_...')\n" +
                "8. Paste it in the 'API Key' field above\n\n" +
                "Endpoint: https://models.inference.ai.azure.com (auto-filled)\n" +
                "Model: gpt-4o-mini (recommended) or gpt-4o\n" +
                "Cost: Free tier available\n\n" +
                "⚠ IMPORTANT: Use 'Tokens (classic)', NOT 'Fine-grained tokens'.\n" +
                "   Classic tokens with zero scopes are all that's needed.",

            "OpenAI" =>
                "╔═══════════════════════════════════════════════════════════╗\n" +
                "║             OpenAI — API Key Setup Guide                 ║\n" +
                "╚═══════════════════════════════════════════════════════════╝\n\n" +
                "1. Go to: https://platform.openai.com/api-keys\n" +
                "2. Click '+ Create new secret key'\n" +
                "3. Give it a name (e.g., 'WitnessBuild')\n" +
                "4. Copy the key (starts with 'sk-...')\n" +
                "5. Paste it in the 'API Key' field above\n\n" +
                "Endpoint: https://api.openai.com (auto-filled)\n" +
                "Model: gpt-4o-mini (recommended, low cost) or gpt-4o\n" +
                "Cost: Pay-per-use (~$0.001 per AI call)\n\n" +
                "Note: You need an OpenAI account with billing enabled.\n" +
                "Free trial credits are available for new accounts.",

            "AzureOpenAI" =>
                "╔═══════════════════════════════════════════════════════════╗\n" +
                "║           Azure OpenAI — API Key Setup Guide             ║\n" +
                "╚═══════════════════════════════════════════════════════════╝\n\n" +
                "1. Go to: https://portal.azure.com\n" +
                "2. Search for 'Azure OpenAI' and open your resource\n" +
                "3. Go to 'Keys and Endpoint' in the left menu\n" +
                "4. Copy 'KEY 1' → paste in 'API Key' field\n" +
                "5. Copy 'Endpoint' → paste in 'Endpoint' field\n" +
                "6. Go to 'Model deployments' → 'Manage Deployments'\n" +
                "7. Note your deployment name → enter in 'Model' field\n\n" +
                "Endpoint: https://<your-resource>.openai.azure.com\n" +
                "Model: Your deployment name (e.g., gpt-4o-mini)\n" +
                "Cost: Azure billing (enterprise rates)\n\n" +
                "Note: Requires Azure subscription with OpenAI access approved.",

            "AwsBedrock" =>
                "╔═══════════════════════════════════════════════════════════╗\n" +
                "║           AWS Bedrock — API Key Setup Guide              ║\n" +
                "╚═══════════════════════════════════════════════════════════╝\n\n" +
                "1. Go to: https://console.aws.amazon.com/iam\n" +
                "2. Create or select an IAM user\n" +
                "3. Attach policy: 'AmazonBedrockFullAccess' (or custom with bedrock:InvokeModel)\n" +
                "4. Go to 'Security credentials' → 'Create access key'\n" +
                "5. Copy Access Key ID → paste in 'AWS Access Key' field\n" +
                "6. Copy Secret Access Key → paste in 'AWS Secret Key' field\n" +
                "7. Set AWS Region (e.g., us-east-1)\n\n" +
                "Model: anthropic.claude-3-5-sonnet-20241022-v2:0 (recommended)\n" +
                "Cost: AWS pay-per-use billing\n\n" +
                "⚠ IMPORTANT: Enable model access in AWS Bedrock console first:\n" +
                "   Bedrock → Model access → Request access for Claude models.",

            "Ollama" =>
                "╔═══════════════════════════════════════════════════════════╗\n" +
                "║             Ollama — Local Setup Guide                   ║\n" +
                "╚═══════════════════════════════════════════════════════════╝\n\n" +
                "1. Download Ollama: https://ollama.com/download\n" +
                "2. Install and start Ollama\n" +
                "3. Open terminal and run: ollama pull phi3:medium\n" +
                "   (or: ollama pull llama3.1, ollama pull codellama)\n" +
                "4. Ollama runs at http://localhost:11434 (auto-filled)\n\n" +
                "API Key: Not required (leave empty)\n" +
                "Model: phi3:medium (recommended) or any pulled model\n" +
                "Cost: Free (runs locally on your machine)\n\n" +
                "Requirements: ~8 GB RAM for phi3:medium\n" +
                "Best for: Air-gapped environments, privacy-sensitive data.",

            _ =>
                "Select an AI provider from the dropdown to see setup instructions.\n\n" +
                "Available providers:\n" +
                "• GitHubCopilot — Easiest setup (free, GitHub PAT)\n" +
                "• OpenAI — Direct API access (pay-per-use)\n" +
                "• AzureOpenAI — Enterprise/compliance (Azure billing)\n" +
                "• AwsBedrock — AWS native (SigV4 auth)\n" +
                "• Ollama — Local/air-gapped (free, no internet)\n" +
                "• None — Disable AI entirely"
        };

        var guideForm = new Form
        {
            Text = $"API Key Setup Guide — {provider}",
            Size = new Size(620, 520),
            StartPosition = FormStartPosition.CenterParent,
            Font = new Font("Segoe UI", 9.5f),
            MaximizeBox = false,
            MinimizeBox = false,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            BackColor = Color.FromArgb(30, 30, 30)
        };

        var txtGuide = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = Color.FromArgb(30, 30, 30),
            ForeColor = Color.FromArgb(220, 220, 220),
            Font = new Font("Consolas", 10f),
            BorderStyle = BorderStyle.None,
            Text = guide,
            Padding = new Padding(12)
        };

        guideForm.Controls.Add(txtGuide);
        guideForm.ShowDialog(this);
    }

    private void ShowAiChatbot()
    {
        if (_cmbAiProvider.Text == "None")
        {
            MessageBox.Show("Please select an AI provider first.\n\nGo to the AI Agent tab and configure a provider (e.g., GitHubCopilot).",
                "AI Not Configured", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var chatForm = new Form
        {
            Text = "💬 WitnessBuild AI Assistant",
            Size = new Size(750, 600),
            StartPosition = FormStartPosition.CenterParent,
            Font = new Font("Segoe UI", 9.5f),
            MinimumSize = new Size(500, 400),
            BackColor = Color.FromArgb(30, 30, 30)
        };

        var chatHistory = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = Color.FromArgb(30, 30, 30),
            ForeColor = Color.FromArgb(220, 220, 220),
            Font = new Font("Consolas", 9.5f),
            BorderStyle = BorderStyle.None
        };

        // Welcome message
        chatHistory.AppendText("🤖 WitnessBuild AI Assistant\n");
        chatHistory.AppendText("════════════════════════════════════════\n");
        chatHistory.AppendText($"Provider: {_cmbAiProvider.Text} | Model: {_txtAiModel.Text}\n\n");
        chatHistory.AppendText("Ask me anything about WitnessBuild:\n");
        chatHistory.AppendText("  • How to configure SSH settings?\n");
        chatHistory.AppendText("  • How does the 5-stage pipeline work?\n");
        chatHistory.AppendText("  • How to generate API keys?\n");
        chatHistory.AppendText("  • What does the evidence bundle contain?\n");
        chatHistory.AppendText("  • How to set up Jenkins integration?\n");
        chatHistory.AppendText("  • How to troubleshoot build failures?\n");
        chatHistory.AppendText("  • What AI agents are available?\n\n");

        // Quick question buttons
        var quickPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 40,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = Color.FromArgb(40, 40, 40),
            Padding = new Padding(4, 4, 4, 4)
        };

        var quickQuestions = new[]
        {
            "How to setup SSH?",
            "How does pipeline work?",
            "API key setup?",
            "What AI agents exist?",
            "Troubleshoot errors?"
        };

        // Input panel
        var inputPanel = new Panel { Dock = DockStyle.Bottom, Height = 45, BackColor = Color.FromArgb(40, 40, 40), Padding = new Padding(8, 8, 8, 8) };
        var txtInput = new TextBox
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(50, 50, 50),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f),
            PlaceholderText = "Type your question and press Enter..."
        };

        var btnSend = new Button
        {
            Text = "Send", Dock = DockStyle.Right, Width = 70,
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(0, 120, 80),
            ForeColor = Color.White, Font = new Font("Segoe UI", 9f, FontStyle.Bold)
        };

        inputPanel.Controls.Add(txtInput);
        inputPanel.Controls.Add(btnSend);

        // Quick button handler
        foreach (var q in quickQuestions)
        {
            var btn = new Button
            {
                Text = q, AutoSize = true, Height = 28,
                FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(60, 60, 60),
                ForeColor = Color.FromArgb(180, 180, 255), Font = new Font("Segoe UI", 8f),
                Margin = new Padding(2)
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 80);
            btn.Click += (_, _) => { txtInput.Text = q; btnSend.PerformClick(); };
            quickPanel.Controls.Add(btn);
        }

        // Send handler
        var isBusy = false;
        async Task SendQuestion()
        {
            var question = txtInput.Text.Trim();
            if (string.IsNullOrWhiteSpace(question) || isBusy) return;
            isBusy = true;
            btnSend.Enabled = false;
            txtInput.Enabled = false;

            chatHistory.AppendText($"👤 You: {question}\n\n");
            chatHistory.AppendText("🤖 Thinking...\n");
            chatHistory.ScrollToCaret();
            txtInput.Clear();

            try
            {
                var cfg = ToSettings();
                using var ai = new AiService(cfg.BuildAiConfig());
                var systemPrompt =
                    "You are the WitnessBuild AI Assistant — an expert on the WitnessBuild application. " +
                    "WitnessBuild is a .NET 8 Windows Forms tool that automates witness build evidence collection. " +
                    "It has a 5-stage pipeline: Stage 1 (Pre-Flight Checks & artifact download), Stage 2 (PowerPoint recording), " +
                    "Stage 3 (Jenkins build trigger/monitor), Stage 4 (SSH script execution with typewriter effect), " +
                    "Stage 5 (Evidence hashing & manifest). " +
                    "The Settings UI has 5 tabs: Tab 1 (Jenkins/General), Tab 2 (PPT Slides + Timing), Tab 3 (SSH/Run Pipeline), " +
                    "Tab 4 (File Copy), Tab 5 (AI Agent). " +
                    "AI providers supported: Ollama (local, free), OpenAI (cloud, API key), AzureOpenAI (enterprise, API key), " +
                    "AwsBedrock (AWS, SigV4 signing), GitHubCopilot (GitHub PAT, free tier). " +
                    "AI agents: Script Parser (push folder extraction), Build Failure Diagnosis (console log analysis), " +
                    "Evidence Summarizer (ai_summary.md), Recovery Advisor (fix suggestions), Witness Script Generator. " +
                    "SSH setup: needs SSH Host, User, Key path (auto-detected from ~/.ssh/). " +
                    "Jenkins setup: needs URL, username, API token (generate from Jenkins user config page). " +
                    "For API key setup: GitHubCopilot needs a Classic PAT with zero scopes from github.com/settings/tokens; " +
                    "OpenAI needs key from platform.openai.com/api-keys; Azure needs key from Azure Portal; " +
                    "AWS Bedrock needs IAM access key with bedrock:InvokeModel; Ollama needs no key. " +
                    "Evidence bundle includes: SHA-256 hashes, evidence manifest, console logs, recorded video, screenshots. " +
                    "Keep answers concise, practical, and step-by-step. Use numbered steps for how-to answers.";

                var response = await ai.ChatAsync(systemPrompt, question);

                // Remove the "Thinking..." line
                var text = chatHistory.Text;
                var thinkIdx = text.LastIndexOf("🤖 Thinking...", StringComparison.Ordinal);
                if (thinkIdx >= 0)
                {
                    chatHistory.Select(thinkIdx, "🤖 Thinking...\n".Length);
                    chatHistory.SelectedText = "";
                }

                if (response is not null)
                {
                    chatHistory.AppendText($"🤖 AI: {response.Trim()}\n\n");
                }
                else
                {
                    var detail = string.IsNullOrWhiteSpace(ai.LastError) ? "Check your AI provider settings." : ai.LastError;
                    chatHistory.AppendText($"🤖 AI: Sorry, I couldn't get a response.\n   Reason: {detail}\n\n");
                }
            }
            catch (Exception ex)
            {
                var text = chatHistory.Text;
                var thinkIdx = text.LastIndexOf("🤖 Thinking...", StringComparison.Ordinal);
                if (thinkIdx >= 0)
                {
                    chatHistory.Select(thinkIdx, "🤖 Thinking...\n".Length);
                    chatHistory.SelectedText = "";
                }
                chatHistory.AppendText($"🤖 Error: {ex.Message}\n\n");
            }
            finally
            {
                isBusy = false;
                btnSend.Enabled = true;
                txtInput.Enabled = true;
                chatHistory.ScrollToCaret();
                txtInput.Focus();
            }
        }

        btnSend.Click += async (_, _) => await SendQuestion();
        txtInput.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await SendQuestion(); } };

        chatForm.Controls.Add(chatHistory);
        chatForm.Controls.Add(quickPanel);
        chatForm.Controls.Add(inputPanel);
        chatForm.ShowDialog(this);
    }

}