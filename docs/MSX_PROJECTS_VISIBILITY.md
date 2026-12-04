# MSX projects — visibility status and next steps

Updated 2026-12-04. This document records what was done to make the three MSX projects discoverable,
what is already automated, and what still requires a human action. It covers the repositories, the
project sites, the blog posts, the shared hub and the GitHub profile.

## 1. The portfolio

| Project | Repository | Site | Latest release |
| --- | --- | --- | --- |
| King's Valley II remake | [kings-valley-2](https://github.com/wagenheimer/kings-valley-2) | [site](https://wagenheimer.github.io/kings-valley-2/) | v1.1.2 |
| King's Valley I reconstruction | [kings-valley-1](https://github.com/wagenheimer/kings-valley-1) | [site](https://wagenheimer.github.io/kings-valley-1/) | v0.1.0 (prerelease) |
| MSXScope (music player) | [MsxAudio](https://github.com/wagenheimer/MsxAudio) | [site](https://wagenheimer.github.io/MsxAudio/) | v1.3.0 |

Shared hub: <https://wagenheimer.github.io/> — an index with the three projects and a link back from
each project site.

## 2. What was done

### 2.1 Repository metadata

- **Description and homepage** set on all three repositories, with the keywords people actually search
  for ("King's Valley 2", "MSX", "remake", "music player", "ROM extractor").
- **Topics**: 20 on `kings-valley-2`, 14 on `kings-valley-1`, 16 on `MsxAudio`.
- **License**: MIT on all three, with a `NOTICE.md` on the games explaining that Konami content is not
  distributed and that the FRS patches keep their own terms.
- **Wiki disabled** on all three (the wikis were empty).
- **Discussions enabled** on `kings-valley-2` for community levels.
- **Repository renamed** `KingsValley2` → `kings-valley-2` so the URL carries the keyword. GitHub
  redirects the old repository URL, but the old Pages URL (`/KingsValley2/`) now returns 404.

### 2.2 READMEs

- `kings-valley-2`: keyword-led intro, FAQ, screenshots, controls, licensing and a **Related projects**
  section.
- `kings-valley-1`: full rewrite with status, the two editions, what works, evidence table, build/run,
  controls, FAQ and **Related projects**.
- `MsxAudio`: player/extractor highlights, download callout, screenshot gallery, ROM extraction section
  and an FAQ written for search queries ("extract music from an MSX ROM", "play MSX music on PC").
- All three now cross-link each other and the hub.

### 2.3 Project sites (GitHub Pages)

Each site is a static page under `site/`, published by a dedicated `pages.yml` workflow:

- King's Valley II: <https://wagenheimer.github.io/kings-valley-2/>
- King's Valley I: <https://wagenheimer.github.io/kings-valley-1/>
- MSXScope: <https://wagenheimer.github.io/MsxAudio/>

Common technical SEO:

- `canonical`, Open Graph and Twitter cards with a 1200×630 image;
- JSON-LD: `VideoGame` (KV2), `SoftwareApplication` + `FAQPage` (KV1 and MSXScope);
- `sitemap.xml`, `robots.txt`, styled `404.html`;
- GoatCounter analytics (cookie-free, no consent banner);
- one shared sitemap at <https://wagenheimer.github.io/sitemap.xml> listing all four URLs;
- global `robots.txt` at the host root, which is the only one Google reads;
- Google Search Console HTML verification file served at the root of the three sites.

### 2.4 Hub and profile

- `wagenheimer.github.io` is no longer a redirect: it is an index with the three projects, its own
  banner, structured data and analytics.
- `wagenheimer/wagenheimer` is a **profile README** that lists the three projects with site and code
  links. It renders on <https://github.com/wagenheimer>.

### 2.5 Screenshots and GIFs

- King's Valley I: five captures in `docs/media/` (mode select, gameplay, room viewer and two animated
  GIFs), taken from the running application with `PrintWindow`, not from an emulator.
- MSXScope: the existing UI captures are reused by the site; the README gained a download callout and a
  gallery.
- Documentation captures are covered by a note in `NOTICE.md`.

### 2.6 Releases and automation

- **CI** on every push: build and tests on Windows, Linux and macOS.
- **Release** workflow on `v*` tags: self-contained packages for Windows x64, Linux x64, macOS Intel and
  macOS Apple silicon, with an optional macOS signing/notarization path.
- King's Valley I was validated end to end: tag `v0.1.0` produced four artifacts and a prerelease.
- MSXScope continues to publish six targets per release.

### 2.7 Blog posts (English and Portuguese)

| Post | EN | PT |
| --- | --- | --- |
| The MSX Saga: King's Valley I, II and MSXScope | [link](https://wagenheimer.com/blog/rebuilding-kings-valley-1985-from-the-cartridge) | [link](https://wagenheimer.com/pt/blog/rebuilding-kings-valley-1985-from-the-cartridge) |
| MSXScope: extract the music from your MSX cartridges | [link](https://wagenheimer.com/blog/msxscope-extract-music-from-msx-roms) | [link](https://wagenheimer.com/pt/blog/msxscope-extract-music-from-msx-roms) |
| King's Valley II: the remake I always wanted to build | [link](https://wagenheimer.com/blog/kings-valley-ii-remake-dream-level-editor) | [link](https://wagenheimer.com/pt/blog/kings-valley-ii-remake-dream-level-editor) |

- Titles within 40–60 characters, descriptions within 120–160, tags and header images on all of them.
- The three posts link to each other in both languages ("The MSX saga" block).
- The King's Valley II post was updated with the mouse/touch work and the new projects.

### 2.8 External submissions

| List | Pull request |
| --- | --- |
| awesome-game-remakes | [#102](https://github.com/radek-sprta/awesome-game-remakes/pull/102) |
| awesome-monogame | [#45](https://github.com/aloisdeniel/awesome-monogame/pull/45) |
| awesome-msx | [#1](https://github.com/fr3nd/awesome-msx/pull/1) |
| awesome-reverse-engineered | [#113](https://github.com/alexgaoth/awesome-reverse-engineered/pull/113) |

## 3. What still requires a human action

These cannot be done through an API or need an account decision.

### 3.1 Five-minute tasks

1. **Pin the three repositories** on the GitHub profile (Customize your pins). There is no API for it.
2. **Upload the social previews** (Settings → Social preview, one per repository). Ready-made 1280×630
   files are in `Downloads/social-previews/`:
   `kings-valley-1.png`, `kings-valley-2.png`, `msxscope.png`.
3. **Search Console**: create the properties
   `https://wagenheimer.github.io/kings-valley-1/` and `https://wagenheimer.github.io/MsxAudio/`,
   verify with the HTML file already served at each root, then submit
   `https://wagenheimer.github.io/sitemap.xml`. The old `/KingsValley2/` property must be replaced by
   `/kings-valley-2/`.

### 3.2 Distribution (the real bottleneck)

The technical SEO is in place; the projects still have very few stars (0 on King's Valley I). Nothing
beats real links:

- **itch.io** page for each playable project, pointing to the repository.
- **MSX.org** news/forum post and the MRC software database.
- **Reddit**: r/MSX, r/retrogaming, r/csharp, r/MonoGame — one post per community, with context.
- **Show HN** (Tuesday–Thursday, 8–11h US Eastern) and **lobste.rs** (invite only).
- **Awesome lists**: follow up on the four pull requests above.

### 3.3 Product follow-ups

- **King's Valley I stable release**: today the only tag is a prerelease, so the repository does not show
  a "Latest release" badge. Tag `v0.2.0` when the next milestone closes.
- **Mouse/touch and mobile**: the feature is planned for both King's Valley projects; the blog announces
  it as a next step, not as a shipped feature.
- **Custom domain** (optional): a domain such as `msx.wagenheimer.com` for the hub would strengthen the
  brand, but it would replace the `github.io` URLs and require a new Search Console property.

## 4. Suggested order

1. Pin the repositories and upload the social previews (10 minutes, immediate visual gain).
2. Search Console properties and sitemap (30 minutes, starts indexing).
3. itch.io and MSX.org (one hour, two permanent backlinks).
4. Reddit and Show HN on separate days.
5. Tag `v0.2.0` for King's Valley I when ready.

## 5. Verification checklist

- `https://wagenheimer.github.io/` returns the three project cards.
- Each project site links back to the hub ("All projects").
- The shared sitemap lists four URLs and is valid XML.
- Every site serves `googleb6ae1b9c7b16fb47.html` with the verification token.
- The three blog posts link to each other in EN and PT.
- `github.com/wagenheimer` shows the profile README with the three projects.

## 6. Notes

- No ROM, disk image, extracted graphics, room dump or recorded audio is distributed in any repository.
- Screenshots in `docs/media/` are documentation captures of the application running with locally
  supplied images; they are covered by the notice described in `NOTICE.md`.
- The old Pages URL `/KingsValley2/` no longer exists; links must use `/kings-valley-2/`.
