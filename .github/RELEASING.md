# Releasing Bavi Motion Patcher

The repository is the package itself; `.github` is never part of a release (Unity ignores hidden folders, and the
workflow leaves them out).

1. Bump `version` in `package.json` and add its section to `CHANGELOG.md` (`## [x.y.z] - date`).
2. Commit and push, then run **Build Release** (Actions tab, or `gh workflow run release.yml -R Rappyr/Bavi-MotionPatcher`):
   it attaches the VPM zip, the `.unitypackage` and `package.json` to a **draft** release tagged with the version, with
   that changelog section as its notes. It stops if the version has no changelog entry or is already released.
3. Check the draft's files, then publish it (`gh release edit <version> -R Rappyr/Bavi-MotionPatcher --draft=false --latest`).
   A published release is immutable: its files and its tag cannot be changed afterwards.
4. Run **Build Repo Listing** in Bavi-VPM (`gh workflow run build-listing.yml -R Rappyr/Bavi-VPM`) so VCC sees it.

## Protections (the same on every Bavi repository, since 2026-12-01)

| Rule | Does |
|---|---|
| Ruleset "Protect main" | No force-push to `main`, no deleting it |
| Ruleset "Protect release tags" | A tag cannot be moved or deleted |
| Immutable releases | A published release's files and tag cannot be changed |
| Actions pinned to exact commits, required | A moved tag of an action cannot change what runs here |
| Dependabot, monthly | One pull request when a pinned action has a newer version, so each update is read before it runs |
