# Release checklist

1. Run `npm test`, start the app with `npm start`, and review the page in a browser.
2. Update `package.json` and `CHANGELOG.md` for the release.
3. Push the reviewed changes to the default branch.
4. Tag that commit with the matching version (for example, `v0.1.0`) and push the tag.
5. Open the draft under **Releases**. Check the release notes, ZIP and SHA-256 checksum, then publish.

The tagged workflow builds the ZIP from the static site and creates a draft release. Publish the first tag once the first usable map is ready.
