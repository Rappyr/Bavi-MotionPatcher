# Releasing Bavi Motion Patcher

The repository is the package itself; `.github` is never part of a release (Unity ignores hidden folders, and the
workflow leaves them out).

1. Bump `version` in `package.json` and add its section to `CHANGELOG.md` (`## [x.y.z] - date`).
2. Commit and push, then run **Build Release** (Actions tab, or `gh workflow run release.yml -R Rappyr/Bavi-MotionPatcher`):
   it attaches the VPM zip, the `.unitypackage` and `package.json` to a release tagged with the version, with that
   changelog section as its notes. It stops if the version has no changelog entry or is already released.
3. Run **Build Repo Listing** in Bavi-VPM (`gh workflow run build-listing.yml -R Rappyr/Bavi-VPM`) so VCC sees it.
