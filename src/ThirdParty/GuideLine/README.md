# GuideLine.WPF

Source from [V4SS3UR/GuideLine.WPF](https://github.com/V4SS3UR/GuideLine.WPF/tree/9fb9eff8a105079925526b857c088649d8bcc0cf), pinned at commit `9fb9eff8a105079925526b857c088649d8bcc0cf`. The upstream README includes the usage example. The repository does not ship a separate sample project.

DeskWidgets builds this WPF library for .NET 8. DeskWidgets uses the upstream `GuideLine_View`, `GuideLineManager`, `GuideLineItem` and `GuideLineStep` for real controls in a single window. The local adaptation lets the host supply the navigation card and refreshes cutouts when the target geometry changes. Layout subscriptions are released when the view is unloaded. Desktop targets use DeskWidgets’ window-level spotlight.

The BSD 3-Clause license is included in this directory and in the Windows distribution archive.
