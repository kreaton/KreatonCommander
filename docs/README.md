# Documentation

[ARCHITECTURE.md](ARCHITECTURE.md) is for developers: how the app is built. The rest of this folder is the user guide.

## Guide to Kreaton Commander

An illustrated, non-technical user guide (A5 booklet, about 46 pages).

| File | What it is |
|---|---|
| `Guide to Kreaton Commander.odt` | The master copy. Edit this one, in LibreOffice Writer. |
| `Guide to Kreaton Commander.pdf` | The finished booklet, exported from the .odt. |
| `images/` | The screenshots and drawings used in the booklet. |

### Editing

1. Open the `.odt` in LibreOffice Writer and make your changes.
2. To add a word to the index: select it, then choose **Insert → Table of Contents and Index → Index Entry**.
3. New chapters and sections use the paragraph styles *Heading 1* and *Heading 2*, so they get numbered and appear in the contents.
4. Before exporting, choose **Tools → Update → Update All** so the contents, the index and the figure numbers are refreshed.
5. Export with **File → Export as PDF** and overwrite `Guide to Kreaton Commander.pdf`.

To replace a picture, right-click it and choose **Replace…**, then pick the new image in `images/`.

The keyboard shortcut chapter mirrors the shortcut list in the program (`KreatonCommander/Help/Shortcuts.cs`); update it when shortcuts change.
