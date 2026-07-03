# WitnessBuild Presentation Generator — Visual Edition
# Professional dark-themed slides with cards, accents, and visual hierarchy
# Reads design settings from appsettings.json (PptDesign section)

$ErrorActionPreference = "Stop"
$outputPath = Join-Path $PSScriptRoot "WitnessBuild_Presentation.pptx"

# ── Load design settings from appsettings.json ──
$settingsFile = Join-Path (Split-Path $PSScriptRoot) "appsettings.json"
if (-not (Test-Path $settingsFile)) { $settingsFile = Join-Path $PSScriptRoot "..\appsettings.json" }

$design = @{
    FontFamily      = "Segoe UI"
    FontSize        = 14
    AccentColor     = "#0A78D4"
    BackgroundColor = "#202030"
    CardColor       = "#283A4A"
    TextColor       = "#FFFFFF"
}

if (Test-Path $settingsFile) {
    try {
        $json = Get-Content $settingsFile -Raw | ConvertFrom-Json
        if ($json.PptDesign) {
            $d = $json.PptDesign
            if ($d.FontFamily)      { $design.FontFamily = $d.FontFamily }
            if ($d.FontSize)        { $design.FontSize = [int]$d.FontSize }
            if ($d.AccentColor)     { $design.AccentColor = $d.AccentColor }
            if ($d.BackgroundColor) { $design.BackgroundColor = $d.BackgroundColor }
            if ($d.CardColor)       { $design.CardColor = $d.CardColor }
            if ($d.TextColor)       { $design.TextColor = $d.TextColor }
            Write-Host "Loaded design from appsettings.json" -ForegroundColor Green
        }
    } catch { Write-Host "Using default design settings" -ForegroundColor Yellow }
}

# Convert hex color string "#RRGGBB" to BGR integer for COM
function HexToBgr([string]$hex) {
    $hex = $hex.TrimStart('#')
    $r = [Convert]::ToInt32($hex.Substring(0,2), 16)
    $g = [Convert]::ToInt32($hex.Substring(2,2), 16)
    $b = [Convert]::ToInt32($hex.Substring(4,2), 16)
    return ($b -shl 16) -bor ($g -shl 8) -bor $r
}

$ppt = New-Object -ComObject PowerPoint.Application
$ppt.Visible = 1
$presentation = $ppt.Presentations.Add()
$presentation.PageSetup.SlideWidth = 960
$presentation.PageSetup.SlideHeight = 540

$userFont = $design.FontFamily

# ── Color Palette (BGR format for COM) ──
# Primary colors from user settings
$cDarkBg       = HexToBgr $design.BackgroundColor
$cAccentBlue   = HexToBgr $design.AccentColor
$cCardBg       = HexToBgr $design.CardColor
$cTextPrimary  = HexToBgr $design.TextColor

# Derived/fixed accent colors for variety
$cAccentGreen  = 0x6AAF2A   # RGB(42,175,106) — success green
$cAccentOrange = 0x0F82F2   # RGB(242,130,15) — warning/highlight
$cAccentPurple = 0x9B4E8B   # RGB(139,78,155) — AI accent
$cAccentRed    = 0x3636E0   # RGB(224,54,54)  — error/problem
$cWhite        = HexToBgr $design.TextColor
$cLightGray    = 0xCCCCCC
$cMedGray      = 0x888888
$cCardBg2      = HexToBgr $design.CardColor   # use card color for alt too
$cGold         = 0x00C8FF   # RGB(255,200,0)  — gold accent

function Add-Slide { $presentation.Slides.Add($presentation.Slides.Count + 1, 12) }

function Set-SlideBg($slide, $color) {
    $slide.FollowMasterBackground = 0
    $slide.Background.Fill.Solid()
    $slide.Background.Fill.ForeColor.RGB = $color
}

function Add-Shape($slide, $l, $t, $w, $h, $fillColor, $radius = 0) {
    if ($radius -gt 0) {
        $sh = $slide.Shapes.AddShape(5, $l, $t, $w, $h)  # msoShapeRoundedRectangle
        $sh.Adjustments.Item(1) = [math]::Min($radius / [math]::Min($w, $h), 0.5)
    } else {
        $sh = $slide.Shapes.AddShape(1, $l, $t, $w, $h)  # msoShapeRectangle
    }
    $sh.Fill.ForeColor.RGB = $fillColor
    $sh.Line.Visible = 0
    return $sh
}

function Add-Text($slide, $l, $t, $w, $h, $txt, $sz = 14, $bold = $false, $color = $cWhite, $font = $userFont, $align = 1) {
    $sh = $slide.Shapes.AddTextbox(1, $l, $t, $w, $h)
    $tf = $sh.TextFrame
    $tf.WordWrap = -1
    $tf.AutoSize = 0
    $tr = $tf.TextRange
    $tr.Text = $txt
    $tr.Font.Size = [int]$sz
    $tr.Font.Bold = $bold
    $tr.Font.Color.RGB = $color
    $tr.Font.Name = $font
    $tr.ParagraphFormat.Alignment = $align
    $tr.ParagraphFormat.SpaceAfter = 4
    return $sh
}

function Add-AccentBar($slide, $t, $color, $w = 80) {
    Add-Shape $slide 48 $t $w 4 $color | Out-Null
}

function Add-Card($slide, $l, $t, $w, $h, $title, $body, $accentColor = $cAccentBlue) {
    Add-Shape $slide $l $t $w $h $cCardBg 12 | Out-Null
    Add-Shape $slide $l $t 5 $h $accentColor | Out-Null
    if ($title) { Add-Text $slide ($l + 16) ($t + 8) ($w - 28) 24 $title 13 $true $accentColor | Out-Null }
    if ($body) {
        $bodyTop = if ($title) { $t + 32 } else { $t + 10 }
        Add-Text $slide ($l + 16) $bodyTop ($w - 28) ($h - ($bodyTop - $t) - 8) $body 11 $false $cLightGray | Out-Null
    }
}

function Add-IconCard($slide, $l, $t, $w, $h, $icon, $title, $desc, $accentColor = $cAccentBlue) {
    Add-Shape $slide $l $t $w $h $cCardBg 10 | Out-Null
    Add-Text $slide ($l + 8) ($t + 6) 36 30 $icon 22 $false $cWhite "Segoe UI Emoji" 2 | Out-Null
    Add-Text $slide ($l + 46) ($t + 6) ($w - 56) 22 $title 11 $true $accentColor | Out-Null
    Add-Text $slide ($l + 46) ($t + 28) ($w - 56) ($h - 34) $desc 9.5 $false $cLightGray | Out-Null
}

function Add-TitleSection($slide, $title, $subtitle = "", $slideNum = "") {
    Add-Shape $slide 0 0 960 70 $cCardBg | Out-Null
    Add-Shape $slide 0 68 960 3 $cAccentBlue | Out-Null
    Add-Text $slide 48 12 700 36 $title 26 $true $cWhite | Out-Null
    if ($subtitle) { Add-Text $slide 48 44 700 24 $subtitle 11 $false $cMedGray | Out-Null }
    if ($slideNum) { Add-Text $slide 870 16 60 28 $slideNum 16 $false $cMedGray "Segoe UI" 3 | Out-Null }
}

Write-Host "Creating slides..." -ForegroundColor Cyan

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 1: Title
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-Shape $s 0 0 960 5 $cAccentBlue | Out-Null
Add-Text $s 80 80 800 30 "AUTOMATED BUILD WITNESS PLATFORM" 13 $false $cAccentBlue "Segoe UI" 2 | Out-Null
Add-Text $s 80 120 800 80 "WitnessBuild" 54 $true $cWhite "Segoe UI Light" 2 | Out-Null
Add-AccentBar $s 208 $cAccentBlue 120

Add-Text $s 80 225 800 40 "Trust Every Build. Prove Every Deployment." 18 $false $cGold "Segoe UI Semibold" 2 | Out-Null

$pills = @(
    @{x=130; t="5-Stage Pipeline"; c=$cAccentBlue},
    @{x=310; t="AI-Powered"; c=$cAccentPurple},
    @{x=450; t="SHA256 Evidence"; c=$cAccentGreen},
    @{x=620; t="Only 4 NuGet Pkgs"; c=$cAccentOrange}
)
foreach ($p in $pills) {
    $sh = Add-Shape $s $p.x 290 150 30 $p.c 15
    $sh.TextFrame.TextRange.Text = $p.t
    $sh.TextFrame.TextRange.Font.Size = 9
    $sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
    $sh.TextFrame.TextRange.Font.Name = "Segoe UI"
    $sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
    $sh.TextFrame.MarginTop = 4
    $sh.TextFrame.MarginBottom = 4
}

Add-Shape $s 0 430 960 110 $cCardBg | Out-Null
Add-Text $s 80 445 800 24 ".NET 8.0  `u{2022}  Windows Forms  `u{2022}  Jenkins  `u{2022}  SSH  `u{2022}  PowerPoint Recording" 12 $false $cMedGray "Segoe UI" 2 | Out-Null
Add-Text $s 80 475 800 24 "6 AI Providers  `u{2022}  5 AI Agents  `u{2022}  Built-In AI Chatbot" 12 $false $cAccentPurple "Segoe UI" 2 | Out-Null
Add-Text $s 80 505 800 20 "April 2026" 10 $false $cMedGray "Segoe UI" 2 | Out-Null
Write-Host "  Slide 1: Title" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 2: Agenda
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Agenda" "" "02"

$col1 = @(
    @{n="01"; t="The Problem"; c=$cAccentRed},
    @{n="02"; t="What is WitnessBuild?"; c=$cAccentBlue},
    @{n="03"; t="Key Features"; c=$cAccentBlue},
    @{n="04"; t="Architecture"; c=$cAccentBlue},
    @{n="05"; t="Technology Stack"; c=$cAccentBlue},
    @{n="06"; t="Pre-Flight Checks"; c=$cAccentGreen},
    @{n="07"; t="PowerPoint Recording"; c=$cAccentGreen},
    @{n="08"; t="Jenkins Build"; c=$cAccentGreen},
    @{n="09"; t="SSH Execution"; c=$cAccentGreen}
)
$col2 = @(
    @{n="10"; t="Auto-Discovery"; c=$cAccentGreen},
    @{n="11"; t="Evidence Writer"; c=$cAccentGreen},
    @{n="12"; t="Cryptographic Integrity"; c=$cAccentOrange},
    @{n="13"; t="Rollback & Reliability"; c=$cAccentOrange},
    @{n="14"; t="User Interface (6 Tabs)"; c=$cAccentBlue},
    @{n="15"; t="Design & Security"; c=$cAccentOrange},
    @{n="16"; t="AI Intelligence"; c=$cAccentPurple},
    @{n="17"; t="AI Agents & Chatbot"; c=$cAccentPurple},
    @{n="18"; t="Roadmap & Q&A"; c=$cAccentGreen}
)

$y = 85
foreach ($item in $col1) {
    Add-Shape $s 48 $y 34 26 $item.c 6 | Out-Null
    Add-Text $s 48 ($y+2) 34 22 $item.n 11 $true $cWhite "Segoe UI" 2 | Out-Null
    Add-Text $s 92 ($y+2) 340 22 $item.t 12 $false $cLightGray | Out-Null
    $y += 44
}
$y = 85
foreach ($item in $col2) {
    Add-Shape $s 488 $y 34 26 $item.c 6 | Out-Null
    Add-Text $s 488 ($y+2) 34 22 $item.n 11 $true $cWhite "Segoe UI" 2 | Out-Null
    Add-Text $s 532 ($y+2) 380 22 $item.t 12 $false $cLightGray | Out-Null
    $y += 44
}
Write-Host "  Slide 2: Agenda" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 3: The Problem
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "The Problem We Solve" "Why manual witnessing fails" "03"

$problems = @(
    @{icon="`u{1F6AB}"; t="No Standardized Process"; d="Manual witnessing varies by team"},
    @{icon="`u{1F4F9}"; t="No Video Evidence"; d="No automated recording of builds"},
    @{icon="`u{1F512}"; t="No Cryptographic Proof"; d="Artifacts can be tampered with"},
    @{icon="`u{23F0}"; t="Hours of Manual Effort"; d="Physical presence per session"},
    @{icon="`u{26A0}"; t="Audit Risk"; d="Incomplete evidence = compliance failure"},
    @{icon="`u{1F4BB}"; t="No SSH Audit Trail"; d="Script execution not reproducible"}
)
$x = 48; $y = 90
foreach ($p in $problems) {
    Add-IconCard $s $x $y 280 68 $p.icon $p.t $p.d $cAccentRed
    $x += 295
    if ($x -gt 700) { $x = 48; $y += 80 }
}

Add-Shape $s 48 420 864 95 $cCardBg2 10 | Out-Null
Add-Shape $s 48 420 5 95 $cAccentOrange | Out-Null
Add-Text $s 66 428 300 24 "THE COST" 14 $true $cAccentOrange | Out-Null
Add-Text $s 66 454 820 50 "`u{2022} 2-4 hours manual effort per witness session`n`u{2022} Risk of audit failure due to incomplete evidence`n`u{2022} No reproducible, tamper-evident build records" 11 $false $cLightGray | Out-Null
Write-Host "  Slide 3: Problem" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 4: What is WitnessBuild?
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "What is WitnessBuild?" "One click `u{2192} Complete auditable evidence" "04"

$features = @(
    @{icon="`u{1F680}"; t="Triggers"; d="Jenkins builds programmatically"},
    @{icon="`u{1F3AC}"; t="Records"; d="Entire process via PowerPoint capture"},
    @{icon="`u{1F4E1}"; t="Executes"; d="Post-build scripts on Linux via SSH"},
    @{icon="`u{1F4E6}"; t="Collects"; d="All artifacts, logs, and checksums"},
    @{icon="`u{1F510}"; t="Generates"; d="SHA256 hashes + evidence manifest"},
    @{icon="`u{2705}"; t="Packages"; d="Single verifiable evidence bundle"}
)
$x = 48; $y = 90
foreach ($f in $features) {
    Add-IconCard $s $x $y 280 68 $f.icon $f.t $f.d $cAccentGreen
    $x += 295
    if ($x -gt 700) { $x = 48; $y += 80 }
}

$sh = Add-Shape $s 200 400 560 60 $cAccentBlue 12
$sh.TextFrame.TextRange.Text = "`u{1F449}  One Click  `u{2192}  Complete Auditable Evidence Package"
$sh.TextFrame.TextRange.Font.Size = 16
$sh.TextFrame.TextRange.Font.Bold = $true
$sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
$sh.TextFrame.TextRange.Font.Name = "Segoe UI"
$sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
$sh.TextFrame.MarginTop = 14
Write-Host "  Slide 4: What is WitnessBuild" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 5: Key Features
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Key Features at a Glance" "" "05"

$feats = @(
    @{icon="`u{2699}"; t="5-Stage Pipeline"; d="Pre-flight `u{2192} Record `u{2192} Build `u{2192} SSH `u{2192} Evidence"; c=$cAccentBlue},
    @{icon="`u{1F3AC}"; t="Screen Recording"; d="PowerPoint native + FFmpeg fallback"; c=$cAccentBlue},
    @{icon="`u{1F527}"; t="Jenkins Integration"; d="Job browse, trigger, real-time logs"; c=$cAccentGreen},
    @{icon="`u{1F4E1}"; t="SSH Automation"; d="Key mgmt, script upload, typewriter"; c=$cAccentGreen},
    @{icon="`u{1F50D}"; t="Auto-Discovery"; d="Services & deliverables detection"; c=$cAccentOrange},
    @{icon="`u{1F512}"; t="Crypto Evidence"; d="SHA256 hashing + JSON manifest"; c=$cAccentOrange},
    @{icon="`u{1F504}"; t="Full Rollback"; d="Automatic cleanup on failure"; c=$cAccentRed},
    @{icon="`u{1F916}"; t="AI Intelligence"; d="6 providers, 5 agents, chatbot"; c=$cAccentPurple},
    @{icon="`u{1F4E6}"; t="Minimal Deps"; d="Only 4 NuGet packages (Microsoft)"; c=$cAccentGreen}
)
$x = 48; $y = 85; $i = 0
foreach ($f in $feats) {
    Add-IconCard $s $x $y 275 68 $f.icon $f.t $f.d $f.c
    $x += 290; $i++
    if ($i % 3 -eq 0) { $x = 48; $y += 80 }
}
Write-Host "  Slide 5: Features" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 6: Architecture
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Architecture Overview" ".NET 8.0 / Windows Forms" "06"

$stages = @(
    @{t="Stage 1`nPre-Flight"; c=$cAccentOrange},
    @{t="Stage 2`nPPT Record"; c=$cAccentBlue},
    @{t="Stage 3`nJenkins"; c=$cAccentGreen},
    @{t="Stage 4`nSSH Scripts"; c=$cAccentGreen},
    @{t="Stage 5`nEvidence"; c=$cAccentPurple}
)
$x = 48
foreach ($st in $stages) {
    $sh = Add-Shape $s $x 95 165 65 $st.c 10
    $sh.TextFrame.TextRange.Text = $st.t
    $sh.TextFrame.TextRange.Font.Size = 11
    $sh.TextFrame.TextRange.Font.Bold = $true
    $sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
    $sh.TextFrame.TextRange.Font.Name = "Segoe UI"
    $sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
    $sh.TextFrame.MarginTop = 10
    if ($x -lt 700) { Add-Text $s ($x + 168) 115 20 30 "`u{2192}" 18 $false $cMedGray "Segoe UI" 2 | Out-Null }
    $x += 182
}

Add-Text $s 48 175 500 24 "HELPER LAYER" 11 $true $cMedGray | Out-Null
Add-Shape $s 48 198 864 3 $cCardBg2 | Out-Null
$helpers = @("JenkinsClient", "SshHelper", "InputSimulator", "Evidence", "AiService")
$x = 48
foreach ($h in $helpers) {
    $sh = Add-Shape $s $x 210 158 35 $cCardBg 8
    $sh.TextFrame.TextRange.Text = $h
    $sh.TextFrame.TextRange.Font.Size = 10
    $sh.TextFrame.TextRange.Font.Color.RGB = $cLightGray
    $sh.TextFrame.TextRange.Font.Name = "Consolas"
    $sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
    $sh.TextFrame.MarginTop = 7
    $x += 172
}

Add-Text $s 48 260 500 24 "EXTERNAL INTEGRATIONS" 11 $true $cMedGray | Out-Null
Add-Shape $s 48 282 864 3 $cCardBg2 | Out-Null
$exts = @(
    @{t="Jenkins`nREST API"; c=$cAccentGreen},
    @{t="SSH / SCP`nOpenSSH"; c=$cAccentGreen},
    @{t="PowerPoint`nCOM Interop"; c=$cAccentBlue},
    @{t="FFmpeg`nFallback"; c=$cAccentOrange},
    @{t="AI APIs`n6 Providers"; c=$cAccentPurple}
)
$x = 48
foreach ($e in $exts) {
    $sh = Add-Shape $s $x 295 158 55 $e.c 8
    $sh.TextFrame.TextRange.Text = $e.t
    $sh.TextFrame.TextRange.Font.Size = 10
    $sh.TextFrame.TextRange.Font.Bold = $true
    $sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
    $sh.TextFrame.TextRange.Font.Name = "Segoe UI"
    $sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
    $sh.TextFrame.MarginTop = 8
    $x += 172
}

Add-Card $s 48 375 270 130 "KEY STATS" "`u{2022} Only 4 NuGet Packages`n`u{2022} All from Microsoft`n`u{2022} Built-in Windows APIs`n`u{2022} STA Thread Model" $cAccentBlue
Add-Card $s 338 375 280 130 "DEPENDENCIES" "`u{2022} .NET 8.0 framework`n`u{2022} PowerPoint (COM)`n`u{2022} OpenSSH (built-in)`n`u{2022} FFmpeg (optional)" $cAccentGreen
Add-Card $s 638 375 274 130 "AI LAYER" "`u{2022} Raw HttpClient calls`n`u{2022} No AI SDKs needed`n`u{2022} SigV4 for AWS Bedrock`n`u{2022} Best-effort, never blocks" $cAccentPurple
Write-Host "  Slide 6: Architecture" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 7: Technology Stack
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Technology Stack" "Only 4 NuGet packages — all Microsoft" "07"

$techs = @(
    @{cat="Runtime"; tech=".NET 8.0 (C# 11+)"; purpose="Core framework"; c=$cAccentBlue},
    @{cat="UI"; tech="Windows Forms"; purpose="Settings & config"; c=$cAccentBlue},
    @{cat="Build Server"; tech="Jenkins REST API"; purpose="Trigger, monitor, artifacts"; c=$cAccentGreen},
    @{cat="Remote Exec"; tech="OpenSSH / SCP"; purpose="Linux communication"; c=$cAccentGreen},
    @{cat="Recording"; tech="PowerPoint COM"; purpose="Native screen capture"; c=$cAccentOrange},
    @{cat="Fallback"; tech="FFmpeg (gdigrab)"; purpose="Alternative capture"; c=$cAccentOrange},
    @{cat="Config"; tech="MS.Extensions.Config"; purpose="JSON + env overrides"; c=$cAccentBlue},
    @{cat="Hashing"; tech="System.Security.Crypto"; purpose="SHA256 / SHA1"; c=$cAccentPurple},
    @{cat="Window Ctrl"; tech="Win32 P/Invoke"; purpose="Focus, minimize"; c=$cAccentBlue},
    @{cat="AI Layer"; tech="HttpClient (raw)"; purpose="6 providers, 5 agents"; c=$cAccentPurple}
)
$y = 85
foreach ($t in $techs) {
    Add-Shape $s 48 $y 8 32 $t.c | Out-Null
    Add-Text $s 66 ($y+4) 120 24 $t.cat 11 $true $t.c | Out-Null
    Add-Text $s 200 ($y+4) 250 24 $t.tech 11 $false $cWhite "Consolas" | Out-Null
    Add-Text $s 470 ($y+4) 440 24 $t.purpose 11 $false $cMedGray | Out-Null
    $y += 38
    if ($y -eq 85 + 38 * 5) { Add-Shape $s 48 ($y+2) 864 1 $cCardBg2 | Out-Null; $y += 8 }
}
Write-Host "  Slide 7: Tech Stack" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 8: Stage 1 — Pre-Flight
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Stage 1 — Pre-Flight Checks" "Validate before pipeline begins" "08"

$checks = @(
    @{t="Output directories writable"; icon="`u{1F4C1}"},
    @{t="Jenkins server connectivity (HTTP GET)"; icon="`u{1F310}"},
    @{t="Download make-papush*.sh from last build"; icon="`u{2B07}"},
    @{t="SSH key exists (generate ed25519 if missing)"; icon="`u{1F511}"},
    @{t="SSH key deployed to Linux host"; icon="`u{1F4E4}"},
    @{t="Linux server reachable (TCP :22)"; icon="`u{1F4E1}"},
    @{t="Remote run directory created"; icon="`u{1F4C2}"}
)
$y = 90
foreach ($ch in $checks) {
    Add-Shape $s 48 $y 864 42 $cCardBg 8 | Out-Null
    Add-Text $s 60 ($y+8) 36 26 $ch.icon 16 $false $cWhite "Segoe UI Emoji" | Out-Null
    Add-Text $s 100 ($y+10) 600 24 $ch.t 12 $false $cLightGray | Out-Null
    Add-Text $s 810 ($y+10) 80 24 "`u{2705}" 14 $false $cAccentGreen "Segoe UI" 3 | Out-Null
    $y += 48
}

$sh = Add-Shape $s 200 ($y + 15) 560 40 $cAccentRed 10
$sh.TextFrame.TextRange.Text = "If any check fails `u{2192} Pipeline aborts with clear error"
$sh.TextFrame.TextRange.Font.Size = 12
$sh.TextFrame.TextRange.Font.Bold = $true
$sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
$sh.TextFrame.TextRange.Font.Name = "Segoe UI"
$sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
$sh.TextFrame.MarginTop = 8
Write-Host "  Slide 8: Stage 1" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 9: Stage 2 — Recording
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Stage 2 — PowerPoint Recording" "Video proof of the entire build" "09"

$steps = @("Launch PowerPoint via COM Interop","Create title slide with metadata","Maximize to full screen","Trigger recording (Win+Shift+R)","Auto-select screen via mouse sim","Minimize console — recording runs")
$y = 90
$n = 1
foreach ($st in $steps) {
    $sh = Add-Shape $s 48 $y 34 30 $cAccentBlue 15
    $sh.TextFrame.TextRange.Text = "$n"
    $sh.TextFrame.TextRange.Font.Size = 12
    $sh.TextFrame.TextRange.Font.Bold = $true
    $sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
    $sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
    $sh.TextFrame.MarginTop = 4
    Add-Text $s 95 ($y+4) 450 24 $st 12 $false $cLightGray | Out-Null
    $y += 40; $n++
}

Add-Card $s 560 90 352 120 "PRIMARY" "PowerPoint native recording`n`u{2192} Embedded video`n`u{2192} MP4 export" $cAccentGreen
Add-Card $s 560 225 352 120 "FALLBACK" "FFmpeg with GDI screen grab`n`u{2192} Ultra-low latency`n`u{2192} Automatic activation" $cAccentOrange
Write-Host "  Slide 9: Stage 2" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 10: Stage 3 — Jenkins
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Stage 3 — Jenkins Build" "Trigger, monitor, collect" "10"

$flow = @(
    @{t="TRIGGER"; d="POST + CSRF"; c=$cAccentOrange},
    @{t="QUEUE"; d="Wait executor"; c=$cAccentOrange},
    @{t="MONITOR"; d="Real-time logs"; c=$cAccentBlue},
    @{t="RECORD"; d="On video"; c=$cAccentBlue},
    @{t="COLLECT"; d="Artifacts"; c=$cAccentGreen},
    @{t="LOG"; d="All outputs"; c=$cAccentGreen}
)
$x = 30
foreach ($f in $flow) {
    $sh = Add-Shape $s $x 90 130 70 $f.c 10
    $sh.TextFrame.TextRange.Text = "$($f.t)`n$($f.d)"
    $sh.TextFrame.TextRange.Font.Size = 10
    $sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
    $sh.TextFrame.TextRange.Font.Name = "Segoe UI"
    $sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
    $sh.TextFrame.MarginTop = 12
    if ($x -lt 780) { Add-Text $s ($x + 133) 110 20 30 "`u{2192}" 16 $false $cMedGray "Segoe UI" 2 | Out-Null }
    $x += 155
}

Add-Card $s 48 185 420 130 "SMART FEATURES" "`u{2022} Recursive job/folder browsing`n`u{2022} Multibranch pipeline support`n`u{2022} Dynamic branch selection`n`u{2022} Configurable timeout (2hr default)`n`u{2022} AI failure diagnosis on error" $cAccentBlue
Add-Card $s 488 185 424 130 "ARTIFACTS COLLECTED" "`u{2022} console.log (full build log)`n`u{2022} console.jsonl (structured)`n`u{2022} build_info.json (metadata)`n`u{2022} All build artifacts`n`u{2022} AI diagnosis report (on failure)" $cAccentGreen
Write-Host "  Slide 10: Stage 3" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 11: Stage 4 — SSH
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Stage 4 — SSH Script Execution" "Typewriter effect for compliance" "11"

$steps = @("Generate witness script (auto or AI)","Upload to Linux via SCP","Open SSH terminal (green-on-black)","Execute with typewriter (40ms/char)","Download evidence via SCP")
$y = 90; $n = 1
foreach ($st in $steps) {
    $sh = Add-Shape $s 48 $y 34 30 $cAccentGreen 15
    $sh.TextFrame.TextRange.Text = "$n"
    $sh.TextFrame.TextRange.Font.Size = 12
    $sh.TextFrame.TextRange.Font.Bold = $true
    $sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
    $sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
    $sh.TextFrame.MarginTop = 4
    Add-Text $s 95 ($y+4) 500 24 $st 12 $false $cLightGray | Out-Null
    $y += 38; $n++
}

Add-Card $s 48 295 420 100 "WHY TYPEWRITER?" "`u{2022} Simulates live execution`n`u{2022} Commands visible in video`n`u{2022} Proves actual execution`n`u{2022} Configurable speed" $cAccentOrange
Add-Card $s 488 295 424 100 "AI FALLBACK" "`u{2022} Regex fails `u{2192} AI parses script`n`u{2022} 0 services `u{2192} AI generates script`n`u{2022} AI finds push folder from ls -R`n`u{2022} All best-effort, never blocks" $cAccentPurple
Write-Host "  Slide 11: Stage 4" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 12: Auto-Discovery
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Auto-Discovery Engine" "No hardcoded service names" "12"

Add-Card $s 48 85 420 290 "" "" $cAccentGreen
Add-Text $s 64 92 390 280 @"
LinuxPushFolder/
`u{251C}`u{2500} 470005948_ServiceA/
`u{2502}  `u{251C}`u{2500} v1.0/
`u{2502}  `u{2502}  `u{251C}`u{2500} Image/   `u{2190} tar.gz, iso
`u{2502}  `u{2502}  `u{2514}`u{2500} Src/
`u{2502}  `u{2514}`u{2500} v2.0/Image/
`u{251C}`u{2500} 470005949_ServiceB/
`u{2502}  `u{2514}`u{2500} v1.0/Iso Image/
`u{2514}`u{2500} 470005950_ServiceC/
"@ 11 $false $cAccentGreen "Consolas" | Out-Null

Add-Card $s 488 85 424 130 "HOW IT WORKS" "`u{2022} SSH traversal of folder structure`n`u{2022} Detect numbered folder naming`n`u{2022} Identify deliverables (tar.gz, iso)`n`u{2022} Generate flat bash (no loops)`n`u{2022} SHA1 checksums per service" $cAccentBlue
Add-Card $s 488 230 424 100 "AI ENHANCEMENT" "`u{2022} Regex fails `u{2192} AI ParseScript`n`u{2022} Parse fails `u{2192} AI FindPushFolder`n`u{2022} 0 services `u{2192} AI generates script`n`u{2022} Falls back to SSH if AI down" $cAccentPurple
Write-Host "  Slide 12: Auto-Discovery" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 13: Evidence Writer
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Stage 5 — Evidence Writer" "Complete evidence bundle" "13"

Add-Card $s 48 85 420 370 "" "" $cAccentGreen
Add-Text $s 64 92 390 360 @"
RunDir/
`u{251C}`u{2500} witness.pptx        (video)
`u{251C}`u{2500} manifest.json       (metadata)
`u{251C}`u{2500} jenkins/
`u{2502}  `u{251C}`u{2500} console.log
`u{2502}  `u{251C}`u{2500} console.jsonl
`u{2502}  `u{2514}`u{2500} build_info.json
`u{251C}`u{2500} scripts/
`u{2502}  `u{2514}`u{2500} witness_script.sh
`u{251C}`u{2500} security/
`u{2502}  `u{2514}`u{2500} sha256sums.txt
`u{251C}`u{2500} media/recording.mp4
`u{2514}`u{2500} ai_summary.md
"@ 10.5 $false $cAccentGreen "Consolas" | Out-Null

Add-Card $s 488 85 424 100 "MANIFEST" "`u{2022} RunId (unique ID)`n`u{2022} JobPath + BuildNumber`n`u{2022} Result + Duration`n`u{2022} SHA256 of every file" $cAccentBlue
Add-Card $s 488 200 424 100 "AI EVIDENCE" "`u{2022} ai_summary.md auto-generated`n`u{2022} Auditor-friendly language`n`u{2022} Summarizes entire bundle`n`u{2022} Labeled as AI-generated" $cAccentPurple
Add-Card $s 488 315 424 100 "INTEGRITY" "`u{2022} SHA256 of EVERY file`n`u{2022} Tamper-evident by design`n`u{2022} MP4 header validation`n`u{2022} Immutable after collection" $cAccentOrange
Write-Host "  Slide 13: Evidence" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 14: Cryptographic Integrity
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Cryptographic Integrity" "Tamper-evident evidence chain" "14"

$methods = @(
    @{icon="`u{1F512}"; t="SHA256 Hashing"; d="Every file hashed"; c=$cAccentBlue},
    @{icon="`u{1F4CB}"; t="JSON Manifest"; d="Metadata + timestamps"; c=$cAccentGreen},
    @{icon="`u{1F6E1}"; t="Immutable Files"; d="Never modified after collection"; c=$cAccentOrange},
    @{icon="`u{1F3AF}"; t="SHA1 Checksums"; d="Per-service on Linux"; c=$cAccentPurple},
    @{icon="`u{1F3AC}"; t="MP4 Validation"; d="Video header check (ftyp)"; c=$cAccentBlue}
)
$x = 48; $y = 90
foreach ($m in $methods) {
    Add-IconCard $s $x $y 275 68 $m.icon $m.t $m.d $m.c
    $x += 290
    if ($x -gt 700) { $x = 48; $y += 80 }
}

Add-Card $s 48 260 864 80 "EXAMPLE sha256sums.txt" "" $cAccentGreen
Add-Text $s 64 285 830 50 "a3b4c5d6e7f8...  jenkins/console.log`ne7f8g9h0a1b2...  scripts/witness_script.sh`ni1j2k3l4m5n6...  media/recording.mp4" 10 $false $cAccentGreen "Consolas" | Out-Null

$sh = Add-Shape $s 200 370 560 45 $cAccentOrange 10
$sh.TextFrame.TextRange.Text = "`u{1F6E1}  Tamper-evident: Any modification changes the hash"
$sh.TextFrame.TextRange.Font.Size = 13
$sh.TextFrame.TextRange.Font.Bold = $true
$sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
$sh.TextFrame.TextRange.Font.Name = "Segoe UI"
$sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
$sh.TextFrame.MarginTop = 10
Write-Host "  Slide 14: Integrity" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 15: Rollback
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Rollback & Reliability" "Automatic cleanup on failure" "15"

$rollbacks = @(
    @{what="PowerPoint Recording"; how="Stop recording, close without saving"; icon="`u{1F3AC}"},
    @{what="Jenkins Build"; how="Stop build + delete build"; icon="`u{1F527}"},
    @{what="Remote Linux Files"; how="SSH: rm -rf {RemoteRunDir}"; icon="`u{1F4E1}"},
    @{what="Local Run Directory"; how="Delete with 3x retry logic"; icon="`u{1F4C1}"}
)
$y = 90
foreach ($r in $rollbacks) {
    Add-Shape $s 48 $y 864 55 $cCardBg 8 | Out-Null
    Add-Text $s 60 ($y+4) 40 40 $r.icon 22 $false $cWhite "Segoe UI Emoji" | Out-Null
    Add-Text $s 108 ($y+6) 280 24 $r.what 13 $true $cAccentRed | Out-Null
    Add-Text $s 108 ($y+28) 400 22 $r.how 11 $false $cLightGray | Out-Null
    Add-Text $s 780 ($y+14) 120 24 "AUTO `u{2714}" 11 $true $cAccentGreen "Segoe UI" 3 | Out-Null
    $y += 62
}

Add-Card $s 48 345 420 120 "DESIGN" "`u{2022} Every step is best-effort`n`u{2022} One failure doesn't block others`n`u{2022} 3 retries with 2s delay`n`u{2022} AI suggests recovery fixes" $cAccentOrange
Add-Card $s 488 345 424 120 "TIMEOUTS" "`u{2022} HTTP: 30 seconds`n`u{2022} Builds: configurable (2hr)`n`u{2022} SSH: 120 seconds`n`u{2022} AI: 30s (configurable)" $cAccentBlue
Write-Host "  Slide 15: Rollback" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 16: User Interface
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "User Interface — 6 Tabs" "Comprehensive settings & control" "16"

$tabs = @(
    @{n="1"; t="Jenkins / General"; d="URL, credentials, job, branch"; c=$cAccentGreen},
    @{n="2"; t="PPT + Design"; d="Slides, theme, font, colors"; c=$cAccentBlue},
    @{n="3"; t="SSH / Run Pipeline"; d="Host, key, test, `u{25B6} Run"; c=$cAccentGreen},
    @{n="4"; t="File Copy"; d="3-stage copy pipeline"; c=$cAccentOrange},
    @{n="5"; t="AI Agent"; d="Provider, key, chatbot, guide"; c=$cAccentPurple},
    @{n="6"; t="Script Prepare"; d="Script path, post-commands"; c=$cAccentBlue}
)
$x = 48; $y = 90; $i = 0
foreach ($tab in $tabs) {
    $sh = Add-Shape $s $x $y 280 90 $cCardBg 10
    $nsh = Add-Shape $s ($x + 10) ($y + 10) 36 36 $tab.c 18
    $nsh.TextFrame.TextRange.Text = $tab.n
    $nsh.TextFrame.TextRange.Font.Size = 16
    $nsh.TextFrame.TextRange.Font.Bold = $true
    $nsh.TextFrame.TextRange.Font.Color.RGB = $cWhite
    $nsh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
    $nsh.TextFrame.MarginTop = 5
    Add-Text $s ($x + 55) ($y + 8) 210 24 $tab.t 12 $true $tab.c | Out-Null
    Add-Text $s ($x + 55) ($y + 32) 210 50 $tab.d 10 $false $cLightGray | Out-Null
    $x += 295; $i++
    if ($i % 3 -eq 0) { $x = 48; $y += 102 }
}

Add-Card $s 48 300 420 90 "SMART FEATURES" "`u{2022} Recursive Jenkins job browser`n`u{2022} Live SSH test   `u{2022} Dynamic branches`n`u{2022} Auto-save   `u{2022} `u{1F4D6} Guide   `u{2022} `u{1F4AC} AI Chat" $cAccentBlue
Add-Card $s 488 300 424 90 "SLIDE DESIGN (Tab 2)" "`u{2022} 9 theme presets (Dark Navy `u{2192} Classic White)`n`u{2022} 8 font families + title font size`n`u{2022} Color pickers: Bg, Title, Subtitle`n`u{2022} Live preview panel" $cAccentOrange
Write-Host "  Slide 16: UI" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 17: Design & Security
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "Design Decisions & Security" "" "17"

Add-Card $s 48 85 420 200 "DESIGN DECISIONS" "`u{2022} Only 4 NuGet — reduce supply chain risk`n`u{2022} COM Interop — native recording quality`n`u{2022} OpenSSH processes — all Windows`n`u{2022} Flat scripts — auditor readability`n`u{2022} Typewriter — prove execution on video`n`u{2022} AI via HttpClient — no SDKs`n`u{2022} STA Thread — required for COM" $cAccentBlue
Add-Card $s 488 85 424 200 "SECURITY" "`u{2022} Jenkins: Basic Auth + CSRF crumbs`n`u{2022} SSH: ED25519 key-based auth`n`u{2022} SHA256 hashing of all evidence`n`u{2022} Only 4 NuGet from Microsoft`n`u{2022} No third-party SDKs/AI libs`n`u{2022} AWS: SigV4 via System.Security`n`u{2022} Credentials via env vars" $cAccentOrange
Write-Host "  Slide 17: Design" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 18: AI Providers
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "AI-Powered Intelligence" "6 Providers, 5 Agents, No External SDKs" "18"

$providers = @(
    @{icon="`u{1F4BB}"; t="Ollama"; d="Local (localhost:11434)`nFree — air-gapped"; c=$cAccentGreen},
    @{icon="`u{2728}"; t="OpenAI"; d="Cloud API`nPay-per-use"; c=$cAccentBlue},
    @{icon="`u{2601}"; t="Azure OpenAI"; d="Azure cloud`nEnterprise"; c=$cAccentBlue},
    @{icon="`u{1F4E6}"; t="AWS Bedrock"; d="SigV4 signing`nPay-per-use"; c=$cAccentOrange},
    @{icon="`u{1F916}"; t="GitHub Copilot"; d="GitHub Models`nFree tier"; c=$cAccentPurple},
    @{icon="`u{26D4}"; t="None"; d="AI disabled`nPipeline works"; c=$cAccentRed}
)
$x = 48; $y = 90; $i = 0
foreach ($pr in $providers) {
    Add-IconCard $s $x $y 275 75 $pr.icon $pr.t $pr.d $pr.c
    $x += 290; $i++
    if ($i % 3 -eq 0) { $x = 48; $y += 88 }
}

Add-Card $s 48 275 864 100 "IMPLEMENTATION" "`u{2022} AiService.cs (~450 lines) — lightweight LLM client using raw HttpClient`n`u{2022} AWS Bedrock: Full SigV4 signing via System.Security.Cryptography`n`u{2022} All agents return null on failure — pipeline ALWAYS continues`n`u{2022} Best-effort, advisory only — core pipeline stays deterministic" $cAccentPurple
Write-Host "  Slide 18: AI Providers" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 19: AI Agents
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "AI Agents & User Experience" "5 agents + built-in chatbot" "19"

$agents = @(
    @{icon="`u{1F4DC}"; t="Script Parser"; d="Regex fails `u{2192} LLM extracts pushFolder + services"; c=$cAccentBlue},
    @{icon="`u{1F6A8}"; t="Build Failure Diagnosis"; d="Jenkins fails `u{2192} root cause + fix"; c=$cAccentRed},
    @{icon="`u{1F4CA}"; t="Evidence Summarizer"; d="Success `u{2192} ai_summary.md report"; c=$cAccentGreen},
    @{icon="`u{1F6E0}"; t="Recovery Advisor"; d="Stage fails `u{2192} step-by-step recovery"; c=$cAccentOrange},
    @{icon="`u{1F4DD}"; t="Witness Script Gen"; d="0 services `u{2192} AI generates bash script"; c=$cAccentPurple}
)
$y = 85
foreach ($a in $agents) {
    Add-IconCard $s 48 $y 530 52 $a.icon $a.t $a.d $a.c
    $y += 58
}

Add-Card $s 598 85 314 80 "`u{1F4D6} Setup Guide" "Provider-specific API key instructions`nChanges per selected provider" $cAccentBlue
Add-Card $s 598 175 314 80 "`u{1F4AC} Ask AI Chatbot" "Interactive Q&A about WitnessBuild`nQuick-question buttons" $cAccentPurple
Add-Card $s 598 265 314 80 "`u{1F916} Test Connection" "One-click AI validation`nResponse time + model" $cAccentGreen

$sh = Add-Shape $s 130 390 700 45 $cAccentPurple 10
$sh.TextFrame.TextRange.Text = "Key: AI is best-effort. If AI fails `u{2192} pipeline continues via fallback."
$sh.TextFrame.TextRange.Font.Size = 12
$sh.TextFrame.TextRange.Font.Bold = $true
$sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
$sh.TextFrame.TextRange.Font.Name = "Segoe UI"
$sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
$sh.TextFrame.MarginTop = 10
Write-Host "  Slide 19: AI Agents" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 20: Roadmap
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-TitleSection $s "What's Next — Roadmap" "" "20"

$completed = @("AI Integration — 6 providers, 5 agents","AI Script Parsing — replaces regex","Build Failure Diagnosis","Evidence Summarization — ai_summary.md","Witness Script Generation","Setup Guide + AI Chatbot")
$y = 85
Add-Text $s 48 $y 300 22 "COMPLETED" 13 $true $cAccentGreen | Out-Null
$y += 26
foreach ($c in $completed) {
    Add-Shape $s 48 $y 8 22 $cAccentGreen | Out-Null
    Add-Text $s 64 $y 400 22 "`u{2705}  $c" 10.5 $false $cLightGray | Out-Null
    $y += 24
}

$y = 85
Add-Text $s 500 $y 300 22 "NEAR-TERM" 13 $true $cAccentOrange | Out-Null
$y += 26
foreach ($n in @("Replace FFmpeg with Win.Graphics.Capture","Digital signatures (PKI)")) {
    Add-Shape $s 500 $y 8 22 $cAccentOrange | Out-Null
    Add-Text $s 516 $y 400 22 "`u{25CB}  $n" 10.5 $false $cLightGray | Out-Null
    $y += 24
}
$y += 12
Add-Text $s 500 $y 300 22 "MID-TERM" 13 $true $cAccentBlue | Out-Null
$y += 26
foreach ($m in @("Azure DevOps / GitHub Actions","Build failure prediction (ML)")) {
    Add-Shape $s 500 $y 8 22 $cAccentBlue | Out-Null
    Add-Text $s 516 $y 400 22 "`u{25CB}  $m" 10.5 $false $cLightGray | Out-Null
    $y += 24
}
$y += 12
Add-Text $s 500 $y 300 22 "LONG-TERM" 13 $true $cMedGray | Out-Null
$y += 26
foreach ($lt in @("Shared AI service","Web dashboard + NL queries")) {
    Add-Shape $s 500 $y 8 22 $cMedGray | Out-Null
    Add-Text $s 516 $y 400 22 "`u{25CB}  $lt" 10.5 $false $cMedGray | Out-Null
    $y += 24
}
Write-Host "  Slide 20: Roadmap" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# SLIDE 21: Thank You
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$s = Add-Slide
Set-SlideBg $s $cDarkBg
Add-Shape $s 0 0 960 5 $cAccentBlue | Out-Null
Add-Shape $s 0 535 960 5 $cAccentBlue | Out-Null

Add-Text $s 80 70 800 60 "Thank You!" 48 $true $cWhite "Segoe UI Light" 2 | Out-Null
Add-AccentBar $s 140 $cGold 100
Add-Text $s 80 155 800 35 "WitnessBuild v1.0" 22 $false $cAccentBlue "Segoe UI" 2 | Out-Null

$stats = @(
    @{n="5"; t="Pipeline`nStages"; c=$cAccentBlue},
    @{n="6"; t="AI`nProviders"; c=$cAccentPurple},
    @{n="5"; t="AI`nAgents"; c=$cAccentGreen},
    @{n="4"; t="NuGet`nPackages"; c=$cAccentOrange}
)
$x = 170
foreach ($st in $stats) {
    $sh = Add-Shape $s $x 210 130 90 $st.c 12
    $sh.TextFrame.TextRange.Text = "$($st.n)`n$($st.t)"
    $sh.TextFrame.TextRange.Font.Size = 14
    $sh.TextFrame.TextRange.Font.Bold = $true
    $sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
    $sh.TextFrame.TextRange.Font.Name = "Segoe UI"
    $sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
    $sh.TextFrame.MarginTop = 10
    $x += 155
}

Add-Text $s 80 340 800 35 "Trust Every Build. Prove Every Deployment." 20 $true $cGold "Segoe UI Semibold" 2 | Out-Null
Add-Text $s 80 400 800 50 ".NET 8.0  `u{2022}  Windows Forms  `u{2022}  Jenkins  `u{2022}  SSH  `u{2022}  PowerPoint  `u{2022}  SHA256" 12 $false $cMedGray "Segoe UI" 2 | Out-Null

$sh = Add-Shape $s 350 450 260 50 $cAccentBlue 12
$sh.TextFrame.TextRange.Text = "Questions?"
$sh.TextFrame.TextRange.Font.Size = 22
$sh.TextFrame.TextRange.Font.Bold = $true
$sh.TextFrame.TextRange.Font.Color.RGB = $cWhite
$sh.TextFrame.TextRange.Font.Name = "Segoe UI"
$sh.TextFrame.TextRange.ParagraphFormat.Alignment = 2
$sh.TextFrame.MarginTop = 8
Write-Host "  Slide 21: Thank You" -ForegroundColor Gray

# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Save
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
$presentation.SaveAs($outputPath)
Write-Host "`n`u{2705} Presentation saved: $outputPath" -ForegroundColor Green
Write-Host "   Slides: $($presentation.Slides.Count)" -ForegroundColor Cyan
$presentation.Close()
$ppt.Quit()
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($ppt) | Out-Null
Write-Host "   Done!" -ForegroundColor Gray
