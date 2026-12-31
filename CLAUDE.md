# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

Personal portfolio site (single long page + a `/fetchgithubdata` sub-page) built as a **.NET 11 Blazor WebAssembly client-side** app. Deployed as a static site to GitHub Pages at `janmesarc.online`.

There are **no tests** in this repo — no test project, no test framework wired up. Don't claim "tests pass" as verification; use `dotnet build` and manual browser testing instead. The build is warning-free, so any new warning came from your change.

## Deployment

The `<base href="/" />` in `wwwroot/index.html` is correct for the custom domain — do **not** change it to `/Portfolio/` (the commented-out `sed` step in the workflow is for the project-pages URL, which isn't used).

## Architecture

**Top menu with scroll-spy.** Section IDs live in a single `private static readonly Sections` record array inside `Shared/NavMenu.razor`; the matching `<section id="…">` attributes are on the section components in `Portfolio/Components/`. Keep both in sync, and keep the order in `Pages/Index.razor` matching. `education`, `skills` and `interests` are nested in `AboutMeSection.razor` and keep their IDs so old links work. The hero text is repeated in `wwwroot/index.html`, where it shows until Blazor starts.

**JS interop.** When adding new scroll-driven behavior, prefer extending `wwwroot/js/scripts.js` over adding a new JS file (it's loaded directly from `index.html`, no bundler). Call JS from C# through `TryInvokeAsync`/`TryInvokeVoidAsync` in `Services/JsCalls.cs`; unguarded calls raise warning BL0016. Never write to `Console.Error`: Blazor shows its error bar for it. `BlazorScrollToId` and clicks on section links keep following their target until the visitor scrolls, clicks or types, because Patch notes appears late and moves everything below it.

**Fencing toy.** `Services/FencerSim.cs` is the whole netcode simulation, plain C# without Blazor. `PortfolioFencer` in `scripts.js` runs the frame loop, calls `FencerToy.Frame` and draws. The page shows `FencerSim.cs` to visitors as an embedded resource, so keep that file readable.

**Live feeds.** `Services/FeedService.cs` reads Mastodon (Bluesky only if that fails), GitHub releases and itch.io in the browser, each with a 6 second limit, saved in `sessionStorage` for an hour (5 minutes when a source did not answer). `Services/FeedRules.cs` decides what is shown: posts naming one of my projects, or with a game tag and no AI tag; nothing older than 90 days. With nothing to show, Patch notes and its menu link disappear. New own projects need adding in both files and in `OwnProjectsSection.razor`.

**Styling: game manual.** Colours are tokens on `:root` (day) and `html[data-theme=dark]` (night, the default) in `wwwroot/css/site.css`, one rule per line. Fonts are Dela Gothic One (`--disp`) and Hanken Grotesk (`--sans`). No Bootstrap and no icon font; drawings are inline SVG or canvas. Own projects and jams use their official art, in `wwwroot/images/projects/` and `wwwroot/images/jams/` (600 by 480). Text must pass AA contrast in both editions. Copy rules: no em dashes or `·` separators (date ranges use `→`), first person. The build/version line uses `BuildInfo.BuildDate` (`yy.MM.dd`).

**Social preview card.** `og:image` is `wwwroot/assets/og-card.jpg`, rendered from `tools/og-card/og-card.html` by `tools/og-card/render.ps1` (headless Edge + Pillow). Its copy duplicates the hero (headline, shipped-titles count), so re-render it when those change; don't hand-edit the JPEG.

**Site icon.** `favicon.png`, `favicon.ico` and `icon-192.png` are rendered from `tools/favicon/favicon.html` by `tools/favicon/render.ps1`. Raise `?v=` in `wwwroot/index.html` after a change, because browsers hold on to old icons.

**Analytics.** A Google Analytics tag (`G-9D0H04KM1Y`) is hardcoded in `wwwroot/index.html`. Don't strip it inadvertently when editing the head.

**Layout gotchas.** The menu collapses at 1060px; that number is in both `site.css` and `scripts.js`. On the games shelf the open game's panel sits between the spines through CSS `order`, and `.project-selector` is `display:contents`. Each dark or coloured band sets its own `--focus` colour. Blazor trims whitespace next to `@if`/`@foreach`, so put needed spaces inside C# strings (see `ExperienceSection.razor`).
