## [Unreleased]

### ✨ Highlights ✨

- Add an in-app Command Palette (Ctrl+K / Cmd+K) with a title bar trigger to quickly jump to instances, pages, recipes, and actions
- Support Chinese full-pinyin and initial-letter matching across the Command Palette and local search filters
- Add a collapsible compact mode for the main sidebar to free up horizontal workspace
- Rework the Workspace page into a unified review and layer-management workbench with multi-select batch actions, inline previews, ignore rules, and drag-and-drop support

### Fixed

- Skip corrupted account records on read instead of crashing when loading accounts, opening instances, or launching games
- Fix unchanged working-copy files appearing as modified and binary or large files freezing the Workspace diff preview (#95)

### Added

- Add an in-app Command Palette modal (Ctrl+K / Cmd+K) with grouped results, full keyboard navigation, a centered title bar trigger capsule, a sidebar fallback button when the custom title bar is hidden, and a macOS View menu entry
- Add cached Chinese pinyin and initial-letter search across instances, packages, instance files, recipes, snapshots, and local favorites
- Add a toggle button and View menu action to collapse the main sidebar into a compact icon rail with persistent state
- Add a dropdown menu under the Marketplace button in the collapsed sidebar for quick access to New Instance, Marketplace, Instances, Recipes, and Accounts
- Add compact square thumbnail instance buttons with perimeter progress indicators and detailed hover tooltips

### Changed

- Update the desktop UI framework to Avalonia 12.2 with native frosted-glass blur for overlays and improved macOS acrylic appearance (Avalonia, Huskui.Avalonia)
- Improve card grid and button row alignment across pages and dialogs so full rows fill evenly while trailing rows stay neatly aligned
- Move the custom window title bar to a full-width top bar above the main content and sidebar, and adapt page borders and inner top corners to match sidebar placement
- Rework the Workspace page into a unified review and layer-management workbench with multi-select batch actions, inline previews, ignore rules, and drag-and-drop support (#95)

### Removed

-
