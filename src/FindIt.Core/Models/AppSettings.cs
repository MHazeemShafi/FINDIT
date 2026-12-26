namespace FindIt.Core.Models;

public enum ThemePreference
{
    System,
    Dark,
    Light
}

public sealed record HotkeyConfig(uint Modifiers, uint VirtualKey, string DisplayText)
{
    // Default: Alt + Space (MOD_ALT = 0x0001, VK_SPACE = 0x20)
    public static HotkeyConfig Default => new(0x0001, 0x20, "Alt + Space");
}

public sealed record AppSettings
{
    // General
    public bool StartWithWindows { get; init; } = false;
    public bool StayInTray { get; init; } = true;
    public bool StartMinimized { get; init; } = false;
    public bool ShowNotifications { get; init; } = true;
    public bool NotifyOnIndexingComplete { get; init; } = false;
    public int FloatingQueryTtlMinutes { get; init; } = 5; // 0 = disabled

    // Appearance
    public ThemePreference Theme { get; init; } = ThemePreference.System;
    public bool ReducedMotion { get; init; } = false;
    public string DefaultPreviewMode { get; init; } = "compact"; // compact | expanded | none

    // Search
    public int ResultLimit { get; init; } = 50;
    public int SearchDebounceMs { get; init; } = 75;
    public bool EnableFuzzyMatching { get; init; } = true;
    public bool EnableContentSearch { get; init; } = true;
    public bool SaveSearchHistory { get; init; } = true;

    // Indexing
    public bool BackgroundIndexingEnabled { get; init; } = true;
    public int ExtractionConcurrency { get; init; } = 2; // 1..4
    public int ReconciliationIntervalHours { get; init; } = 6;
    public int MaxExtractFileSizeMb { get; init; } = 50;
    public string ExcludedExtensions { get; init; } = "tmp,log,bak,exe,dll,iso";
    public string ExcludedFolders { get; init; } = "node_modules,.git,bin,obj,__pycache__,.venv";

    // Privacy & Diagnostics
    public bool IncludePathsInDiagnostics { get; init; } = false;

    // Shortcut & Onboarding
    public HotkeyConfig Hotkey { get; init; } = HotkeyConfig.Default;
    public bool OnboardingCompleted { get; init; } = false;
}
