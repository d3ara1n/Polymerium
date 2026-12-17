# Polymerium Brand Assets

Two interlocking rounded-diamond links — gold (`#EEA93B`) paired with a neutral counterpart.

## Files

| File | Colors | Use on |
| --- | --- | --- |
| `logo.svg` | gold + dark brown (`#3A2E1C`) | light backgrounds |
| `logo-dark.svg` | gold + warm off-white (`#E9E4D8`) | dark backgrounds |
| `logo-mono.svg` | single gold | tiny sizes (favicon, 16–32px) or single-color contexts |
| `logo-installer.svg` | amber box + dark-brown logo print | installer / package icons (`logo-installer-256.png`, `logo-installer-512.png` are raster exports) |
| `banner-light.en.webp`, `banner-light.zh.webp` | light | English and Chinese README banners (default) |
| `banner-dark.en.webp`, `banner-dark.zh.webp` | dark | English and Chinese README banners for `prefers-color-scheme: dark` |
| `github-social-preview.jpg` | light | GitHub repository social preview |
| `polymerium.zh.webp` | light | Chinese community sharing |

## Banner

The README banners and homepage share the [HTML artwork](../../website/design/og-home.html). Open it in Chromium, select a language and theme, and keep the full-size preview selected. At a 1440 × 920 viewport with a device scale factor of 2, capture the `.frame` element to get a 2400 × 1260 image. Export each README banner as WebP at quality 90. The design uses system fonts, so check the layout when exporting on another platform.

## Rules

- Keep the background transparent in the SVG logos so each consumer can choose its own surface.
- Never place `logo.svg` (dark-brown variant) directly on dark surfaces; use `logo-dark.svg`.
- Below ~40px the two-tone weave turns to mush; switch to `logo-mono.svg`.
- Do not recolor the gold link — `#EEA93B` is the brand accent and matches the site's primary color.
