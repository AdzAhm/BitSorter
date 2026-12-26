# Distribution

How to publish BitSorter, and what each place needs from you.

## Where each version lives

The current version is **6.3.0**, the SystemVerilog simulator. Its one source is
`BitSorterVersion` in `App/Carried.props`: the start page's version line and the credits read
it, and a test holds the README and this file to it.

| Version | Where |
|---|---|
| In a browser | GitHub Pages, <https://adzahm.github.io/BitSorter/>, published with the Windows download of the same version |
| 6.3.0, on Windows | A zip attached to its GitHub release, holding `BitSorter.exe` alone |
| 6.2.0, on Windows | The same |
| 6.1.0, on Windows | The same |
| 6.0.0, on Windows | The same. It has a security bug that 6.1.0 fixes (`Docs/release/6.1.0/notes.md`) |
| 5.1.0, the last made with Unity | A zip attached to its GitHub release |
| 4.0.0, the puzzle game | Unity Play, as it was released. It is not republished; its source is the `v4.0.0` tag |

How the Unity builds were made, measured and published is this file at the `v5.1.0` tag. 5.1.0's site
is kept as the branch `gh-pages-5.1.0`: to put it back, push that branch over `gh-pages`.

| Command | Output |
|---|---|
| `node App/build.mjs` | the site, `App/dist/` |
| `node App/build.mjs --native win-x64` | the download, `App/dist-native/win-x64/` |

Give the version a number of its own before publishing: it is written on the start page.

## Saves

- **In a browser** the save is in IndexedDB, for the address the page is served at. Private
  windows and "block site storage" settings make BitSorter run fine but forget. That is the
  browser's policy, not something the build can fix. Where the browser keeps nothing, or refuses
  a write -- its storage full -- the chip says so, and a write refused is tried again every five
  seconds (`App/page/files.js`).
- **The save of the Unity version on the same site is brought over once** (`App/page/unity.js`),
  and left where it was. It is found by the address, so this only happens where the new site
  takes the old one's place.
- **Two tabs.** Every save carries a stamp, and `App/page/files.js` tells the other tabs each
  one, with its path. A tab that hears a stamp not its own writes no save until the page is
  loaded again, which the chip offers (FILE, RELOAD THE SAVE).
- **In the download** it is `BitSorter App/progress.json` in the user's local application data.

## GitHub Pages

Served from the `gh-pages` branch. Build first, then `Tools/publish-pages.ps1`, which
force-pushes `App/dist` there and warns if the source is newer than the build. **That replaces
the public site at once**, so it waits for a yes. The branch is one commit, rebuilt every time:
appending builds would add each whole build to the repository, and nobody needs last week's.

Settings, Pages, Source is "Deploy from a branch", `gh-pages` / `(root)`. On the free plan the
repository has to be public.

Every path in the page is relative, so it also runs in a folder of a site. It needs nothing of
the server but static files, `.wasm` among them, and nothing starts with an underscore, which
some hosts refuse.

## GitHub Releases

The download links in the README point at
<https://github.com/AdzAhm/BitSorter/releases/latest>, which resolves to whichever release is
marked latest.

The download is one file, `BitSorter.exe` on Windows, about 20 MB with .NET in it. It is not
signed, so Windows warns before the first run. It has been run on Linux and Windows, never on
macOS.

A release is three things: **a tag** naming one commit for ever, **notes**, and **attached
files**. The tag is the part that gets skipped.

```powershell
git tag -a v6.0.0 -m "BitSorter 6.0.0: ..."
git push origin v6.0.0
gh release create v6.0.0 <zip> --verify-tag --latest --notes-file <notes>
```

The program is not signed, so the notes give the SHA-256 of the zip and of `BitSorter.exe` (`Get-FileHash <file>`), under
"Before you download" on the release page: it is how someone handed a copy tells the real one from a fake.

`-a` stores an author and a date. `git push` on its own does not push tags. `--verify-tag`
refuses to run unless the tag is already on GitHub, and `--latest` is what makes the README's
link resolve.

**What only you can provide:** the version number, the notes, and the decision that a given
commit is worth releasing.

## Describing it

Store pages ask what is in it. BitSorter is a SystemVerilog simulator for the
Digital Systems and Computer Structure course, not a puzzle game: circuits drawn or
written, run on a 4-state event-driven engine, waves, timing, import and export
for ModelSim, and thirty-five Exercises checked by CHECK. Say so first, and
mention that the puzzle game it began as is 4.0.0.

It sends no data anywhere.
