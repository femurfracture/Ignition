# The mod browser's list

Ignition's Mods tab lists the mods in [`mods.json`](mods.json). Each mod has what the browser shows and the steps that install it. Ignition follows the steps, notes every file it writes and keeps a copy of any file it replaces. **Uninstall** takes those files out, puts the replaced ones back and undoes the ini changes.

Mods load through [VISE](https://github.com/letilav0/VISE), the mod loader by Letilav. The Mods tab installs VISE beside the layer's exe, larp's `bin\` or Darner's `darner\` (and installs it first when a mod is installed without it), keeps it up to date by itself (a newer VISE goes in when the launcher starts, when the Mods tab opens or after the game closes, never while it runs), and its **Mods on (VISE)** switch turns VISE, and every mod with it, on or off.

## A mod

```json
{
  "mods": [
    {
      "id": "better-sky",
      "name": "Better Sky",
      "author": "someone",
      "version": "1.2",
      "category": "Visuals",
      "summary": "A brighter, clearer sky.",
      "description": "What the mod does, in a few sentences.",
      "picture": "https://raw.githubusercontent.com/someone/better-sky/main/cover.jpg",
      "page": "https://github.com/someone/better-sky",
      "download": "https://github.com/someone/better-sky/releases/download/v1.2/BetterSky.zip",
      "steps": [
        { "copy": "BetterSky/plugins/**", "to": "plugins" },
        { "copy": "BetterSky/dinput8.dll", "to": "bin" },
        { "ini": "root/options.ini", "section": "picture", "key": "sky", "value": "1" }
      ]
    }
  ]
}
```

| Field | |
|---|---|
| `id` | Letters, digits, `.`, `_` and `-`. It must stay the same: Ignition knows the installed mod by it. |
| `name`, `author` | What the card and the mod's page show. |
| `summary` | Optional: a line or two on the card. Without it, the card shows the start of `description`. |
| `category` | Optional: a word on the card and the page, like `Gameplay` or `Vehicles`. |
| `description` | What the mod's page shows: what the mod does, in a few sentences. |
| `version` | When it changes, the browser offers **Update** to anyone who has an older one. |
| `picture` | The mod's cover: an `https://` picture from the mod's own page or GitHub repository (its banner or a screenshot), shown on its card and its page. **Every mod needs one**: a mod without a cover isn't listed. A wide banner is shown whole on a dark ground. |
| `gallery` | Optional: more `https://` pictures and videos for the mod's page, from its own repository (a YouTube link shows the video's thumbnail and plays in the browser). Most mods need none: see below. |
| `page` | The mod's original repository or page, linked at the end of its description as **Original:**. A mod with `github` links its repository when `page` is left out. |
| `download` | A zip, or a single file. |
| `github`, `asset` | Instead of `version` and `download`: the mod's GitHub repository (`owner/name`) and a pattern (a regular expression) for the file to take from its releases, like `-larp[.]zip$`. Ignition takes the newest release with such a file: its tag is the version (without a leading `v`) and the file the download, so every new release shows up as **Update** without changing this list. Pre-releases are used only when there is nothing else. |
| `steps` | What installing does, in order. With no steps, `.luau` files go into `scripts` and everything else into `plugins`. |
| `darner` | Optional: what differs under Darner, as an object with any of `asset`, `download`, `summary`, `description` and `steps`. A mod without it is listed under Darner only when all its steps go into VISE's folders (`plugins`, `scripts`, `vfs`); `"darner": false` leaves it out there. |
| `ignition` | Optional: the oldest Ignition version that installs the mod right, like `1.10.1`. Older ones leave the mod out of the list. Set it when the steps use an option that came later (`"name": "own"` came in 1.10.1). |

A save file to download goes under the **Save files** filter: give it the `category` `Save file`, and copy it to `saves`.

## Steps

**Copy:** `{ "copy": "<files in the download>", "to": "<place>" }`

- `copy` is a path inside the zip, and may use `*` (any name), `?` (one character) and `**` (any folders). The part before the first wildcard is left off: `BetterSky/plugins/**` copies `BetterSky/plugins/a/b.asi` to `<place>/a/b.asi`. A plain path, like `BetterSky/dinput8.dll`, copies just that file. For a download that isn't a zip, use its file name.
- `to` is one of:
  - `plugins` (VISE's `plugins\`, for `.asi` mods)
  - `scripts` (VISE's `scripts\`, for `.luau` scripts)
  - `vfs` (VISE's `mods\`, for loose files that replace the game's)
  - `mods` (the layer's own mods folder: larp's `mods\`, or Darner's `%LOCALAPPDATA%\darner\mods`, every DLL of which Darner loads)
  - `bin` (the folder of the layer's exe: larp's `bin\` or Darner's `darner\`)

  VISE's folders are beside the layer's exe, in `bin\` or `darner\`.
  - `root` (the package folder)
  - `game` (the game folder)
  - `saves` (beside the game's saves, in `data\<title>\saves\<user>\<configuration>\`: for a save file, its `<name>~<hash>` folder with its `v1\` inside). The player must have saved once, so the folder is there. Every save is backed up to `backups\` first.

  Any of these can have a folder under it, like `plugins/BetterSky`. A path can't leave its place.
- `"name": "own"` (optional, from Ignition 1.10.1) keeps the step's plugins under their own names. Ignition otherwise renames a mod's plugins to `NNN-<name>.asi` for the load order (see below). Use it for a plugin that finds its other files by its own name, like Modmee's `modmee.asi`, which loads `modmee_core\modmee_core.dll`. Such a plugin loads in VISE's own order, by name.

**Ini:** `{ "ini": "<place>/<file>", "section": "<section>", "key": "<key>", "value": "<value>" }`

Sets `key = value` in that ini file, in `[section]`. Leave out `section` for keys at the top of the file. Uninstall puts the old value back, or takes the key out if it wasn't there.

**Bundled:** `{ "bundled": "<file>", "to": "<place>" }`

Copies a file that comes with Ignition. There are three, all in [`bridge/`](bridge/):

- `vicehook-bridge.asi`, a VISE plugin that starts ViceHook, for mods made for ViceHook (see below).
- `dll-bridge.asi`, a VISE plugin that loads every DLL in `plugins\dlls\`, for plain DLL mods (see below).
- `shvi-bridge.asi`, a VISE plugin that starts every plugin in `plugins\shvi\`, for ScriptHook VI plugins (see below).

**Local:** `{ "local": "<place>/<file>", "to": "<place>" }`

Copies a file the package has already, like `bin/dlss/nvngx_dlss.dll`. If the file isn't there, the install stops.

A copy step that finds nothing stops the install, and whatever it did is undone. Mods can't be installed or removed while the game runs.

## On and off, and the load order

## A mod's gallery

A mod's page shows a gallery: its cover first, then the list's own `gallery`, then every picture and video the mod's README shows, read from its GitHub repository (`github`) when the page is opened. Pictures (`![…](…)`, `<img>`, a repository path), a picture that links to a YouTube video, a YouTube link or a GitHub video alone on its line, and `<video>` all count; badges are left out. A video shows its thumbnail and plays in the browser. Nothing is ever made for it.

## Browsing

The browser shows the mods as a grid of cards or as a list, in three sizes; the choice is kept in `launcher.ini` (`mods_view`: grid or list, `mods_card_size`: small, medium or large).

The Mods tab's **Load order** view lists the installed mods, each with a switch, arrows to move it and **Uninstall**. A mod's own page has **Turn off** / **Turn on** too.

- **Off** moves the mod's files into `backups\mods\<id>\off\` and puts back any file they replaced and the ini values it changed. **On** does the opposite. An update keeps a mod that's off, off.
- **Load order**: VISE loads `bin\plugins\*.asi` by name. Each mod's own plugins there (not ones that replace a file) are named `NNN-<name>.asi`, `NNN` being the mod's place, so `001-` loads first. Moving a mod renames its plugins. An update keeps the mod's place.
- The **Mods on (VISE)** switch turns VISE, and every mod with it, on or off at once. Off turns each mod that is on off too (mods VISE doesn't load itself, like a ViceHook mod in `mods\`, included); On brings back exactly those. ReShade goes off and comes back with them. While VISE is off, a mod can't be turned on alone, and a mod installed meanwhile stays off until VISE is on.
- larp and Darner each have their own installed mods (`installed-mods.json` and `installed-mods-darner.json`), so switching the layer shows that layer's.

## ViceHook mods (Kerosene)

Some mods run on ViceHook, a script hook of their own, and come with a `bin\xinput1_4.dll` that only loads `mods\ViceHook.dll`. VISE's loader has that same name, so that file isn't copied: the steps copy the mod's `mods\` folder and the bridge instead, and VISE starts ViceHook through it.

```json
"steps": [
  { "copy": "mods/**", "to": "mods" },
  { "bundled": "vicehook-bridge.asi", "to": "plugins" }
]
```

Darner loads every DLL in its mods folder, ViceHook included, so there the mod's own Darner zip goes in as it is, without the bridge:

```json
"darner": {
  "asset": "-victory-darner[.]zip$",
  "steps": [ { "copy": "mods/**", "to": "mods" } ]
}
```

## Plain DLL mods (Meritline)

VISE only loads plugins that have its `vise_plugin_init`. A mod that is a plain DLL, like Meritline's `Achievements.dll`, goes into `plugins\dlls\`, where neither VISE nor larp loads anything, with the DLL bridge beside it. VISE loads the bridge in the mod's place in the load order, and the bridge loads the DLL. So the mod goes off with VISE like every other mod.

```json
"steps": [
  { "copy": "Achievements.dll", "to": "plugins/dlls" },
  { "bundled": "dll-bridge.asi", "to": "plugins" }
]
```

## ScriptHook VI plugins

A plugin made for hosted ScriptHook VI exports `shvi_plugin_load` and has no `vise_plugin_init`, so VISE can't load it. It goes into `plugins\shvi\` with the files it needs beside it, and the ScriptHook VI bridge goes into `plugins\`. VISE loads the bridge, which gives each plugin the table ScriptHook VI would. `vise.log` says which plugins started and which refused.

```json
"steps": [
  { "copy": "Example.asi", "to": "plugins/shvi" },
  { "bundled": "shvi-bridge.asi", "to": "plugins" }
]
```

Native Settings used the bridge until 0.2.0, when rdtg released a VISE edition. Its entry now installs that edition into `plugins\`.

## Adding a mod

- Take everything from the mod's own GitHub repository: the downloads (with `github` and `asset`, so each new release is picked up), the cover (`picture`, a banner or screenshot from the repository, never one made for it) and the link to it.
- Follow the mod's own install instructions (its INSTALL or README) when writing the steps, and check the result against them.
