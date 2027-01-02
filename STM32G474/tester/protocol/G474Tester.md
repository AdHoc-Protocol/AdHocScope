# Deployment description of G474Tester

**This file is ready to use.** `get-sdk` deploys by it, and you do not have to change anything.

The generator puts the code into the folder `G474Tester` next to this file. The list `Hosts` below says where each part
goes from there, and the words on each line say what uses it.

No line here has a route: every part stays in `G474Tester`, and the build takes it from there.

To have a copy of a part somewhere else, for example in your own project, add a route to its line, for example `[](/D:/MyProject/protocol/)`. Then read
[Routes: where received files go](https://github.com/AdHoc-Protocol/AdHoc-protocol/blob/main/MANUAL.md#routes-where-received-files-go). To deploy again without a new generation, run
`AdHocAgent G474Tester.md` in this folder.

> [!WARNING]
> The folder of a route belongs to the generator. A deployment backs up and deletes files there that an earlier deployment
> wrote and this one does not. At the first deployment, it does this to every file there that it does not write. Never
> route into a project root or a folder with your own code.

Keep the name of this file and keep it next to `G474Tester.cs`: the name pairs it with the folder of the received code.

Documentation: [Deployment and smart merge](https://github.com/AdHoc-Protocol/AdHoc-protocol/blob/main/MANUAL.md#deployment-and-smart-merge) ·
[Routes: where received files go](https://github.com/AdHoc-Protocol/AdHoc-protocol/blob/main/MANUAL.md#routes-where-received-files-go) ·
[A destination folder belongs to the generator](https://github.com/AdHoc-Protocol/AdHoc-protocol/blob/main/MANUAL.md#a-destination-folder-belongs-to-the-generator) ·
[Getting started, step 7](https://github.com/AdHoc-Protocol/AdHoc-protocol/blob/main/GETTING_STARTED.md#step-7-deploy-the-first-code-into-your-project)

## Hosts
- 📁[InC](G474Tester/InC) 
  - 📁[Device](G474Tester/InC/Device) the firmware of the component tester
- 📁[InCS](G474Tester/InCS) 
  - 📁[Console](G474Tester/InCS/Console) the C# client of the tester and ai/g474 tester
- 📁[InTS](G474Tester/InTS) 
  - 📁[Console](G474Tester/InTS/Console) the web page and the command line of the tester

---

## Routes

A route is a Markdown link at the end of a line, after the line's own link. Text between the two is your note, and it can
hold anything but `[`:

```text
📁[Broker](/D:/Out/InJAVA/Broker) the broker of the shop [](/D:/Projects/kafka/broker/protocol/)
                                                         ^^ the filter (empty: every file)
                                                           ^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^ the destination
```

| At the end of a line                        | Meaning                                                                                                       |
|:--------------------------------------------|:--------------------------------------------------------------------------------------------------------------|
| `[](/D:/dir/)` - ends with `/` or `\`       | into that folder. A folder line: its **contents** go into `dir`, the folder itself is not recreated           |
| `[](/D:/dir/Name.java)` - no `/` at the end | exactly that path: a file under that name, a folder as that folder                                            |
| `[*.java](/D:/dir/)`                        | only the files whose path inside the folder of the line matches the mask (see below)                          |
| several routes                              | each one applies: one file can go to several places                                                           |
| `⛔`, or an empty `[]()`                     | skip it, and everything inside it, whatever routes it has or inherits                                         |

A filter is a mask of the path inside the folder of the line: `*` and `?` match in a name, `**/` matches any folders,
`{a,b}` matches either one. Examples: `*.java`, `gen/**`, `**/*Impl*.java`. To use a regular expression instead, write
`re:` before it: `[re:Impl\.java$](/D:/dir/)`. A filter is only for the line of a folder. On the line of a file it has no
effect, and the deployment shows a warning.

A route on a folder applies to everything inside it, each file keeping its path relative to that folder. A route on a line
inside it is added to the inherited one, it does not replace it.

Write a Windows path as `/D:/dir/` (the leading `/` is Markdown's) or as `D:\dir\`; a path with spaces goes in angle
brackets: `</D:/My Projects/dir/>`.

## What a host folder holds

| Inside                | What it is                                                                                    | Deployed                                   |
|:----------------------|:----------------------------------------------------------------------------------------------|:-------------------------------------------|
| `gen`, `lib`          | the generated protocol code and the AdHoc runtime library: what your project runs on          | always, with the host, in their place      |
| licenses (`.md`)      | the terms the code comes under                                                                | always, with the host, in their place      |
| `demo`                | a skeleton of the host: every method you have to provide, with injection points               | only when the list has its line            |
| project files         | what builds the host folder as a project of its own (`Project.csproj`, `package.json`, ...)   | only when the list has their lines         |
| `.cargo` (Rust)       | the build flags of `Cargo.toml`: the processor the code is built for (`target-cpu=x86-64-v2`) | with `Cargo.toml`, or when it has its line |

To ask for a demo or a project file, add its line under the line of its host, one step deeper, written as the lines of the
list are - a hyphen and a space, then:

```text
📁[demo](/D:/Out/InJAVA/Server/demo)
＃[demo.cs](/D:/Out/InCS/Client/demo.cs)
{}[package.json](/D:/Out/InTS/Browser/package.json)
```

With nothing after its link the item goes where its host goes, in its place; a route of its own sends it there **as well**.
Delete the line, and it is not deployed again. A line of your own for a file inside `demo` stays for as long as it carries
a route, a `⛔` or a note.

A Rust host's `Cargo.toml` brings what it builds with: the `.cargo` folder, because Cargo reads the build flags only from a
`.cargo` next to the `Cargo.toml` it builds or above it, and `main.rs`, which brings `demo.rs`. Their lines join the list by
themselves, and the host builds as it is: `cargo run`. `⛔` on one of those lines keeps it out. Your own `Cargo.toml` instead
of ours: copy `.cargo/config.toml` next to it, or give `.cargo` a line with a route there.

A TypeScript host's `package.json` brings `bundle.mjs`, which its script `bundle` runs: `npm run bundle -- page.ts browser`
makes one file of the page with esbuild. Your own `package.json` instead of ours: ask for `bundle.mjs` by its own line, and
run `node bundle.mjs page.ts browser`.

Each deployment writes our `Cargo.toml` again. It lists only the crates that the library of the host uses, so the list follows
the description. Put your own settings in its three regions, as in "Your code inside generated files" below:

| Region            | Where                             | What to put in it                                               |
|:------------------|:----------------------------------|:----------------------------------------------------------------|
| `Release profile` | inside `[profile.release]`        | the values of the release build, for example `opt-level = "z"`  |
| `Dependencies`    | inside `[dependencies]`           | the crates of your own code                                     |
| `Cargo`           | at the end of the file            | your own tables, for example `[profile.dev]` or `[features]`    |

Do not write a crate or a table that the file already has outside the regions. Cargo refuses a key or a table that occurs two
times.

## What a deployment does

1. It compares the list with what arrived. When they differ - a host added, a host gone - it says what changed and where the
   new files would go, and asks whether to deploy now. Lines that still match keep their routes and notes.
2. It copies the files that it deploys into a temporary folder. There it runs the ```before blocks, the formatters and
   the steps below. The received files do not change, so each deployment starts from the same files.
3. It merges each file with your code in the file at its destination. A file that is already the same is not written:
   it keeps its time, so a build does not compile it again.
4. Before it writes over a file or deletes one, it copies the file into a numbered folder next to this file
   (`G474Tester_1`, `G474Tester_2`, ...). `restore.bat`, `restore.ps1` or `restore.sh` in that folder put these files
   back. Then they ask whether to delete the files that the deployment created. A deployment that changes nothing makes
   no folder. Only the newest 10 folders stay: set `keep_backups` in `AdHocAgent.toml` to keep more or fewer.
5. It writes the files to their destinations. For each destination folder it shows how many files are new, changed or
   the same. It names each file that has your code in it, and each file that changed.
6. It runs the ```after blocks: a build or a test run sees the deployed files.

The numbered folder also keeps, in `.description`, the description the deployed code came from. `AdHocAgent MyProtocol.cs~`
compares the one you are editing with it and reports which hosts the changes reach.

## Your code inside generated files

Generated files contain injection points: regions whose content survives every regeneration.

```text
//#region > Connection receiving
    your code
//#endregion > ǺÿÿČ.Project.Connection receiving     <- never edit, move or copy this line: its id finds your code
```

(C#, Python and `Cargo.toml` use `#region` / `#endregion`.) Inside a region, the blocks between `//🌭<` and `//🌭/>` are generated: one you
leave as it is follows the generator, one you edit - change it, comment it out - is yours and stays as you left it;
delete a block to have the generator's version back. Leave the markers alone. After an update the agent marks what
needs a look with `//todo 🔴`. If a region you wrote code in is gone from the new code, the agent shows that code and
asks before dropping it.

## Formatting the code

The agent formats the code that it deploys, in the temporary copy: each language by its formatter, set in
`AdHocAgent.toml` beside the agent - clang-format, prettier, rustfmt, gofmt, ruff, dart format, swift-format. Give a
formatter that is not on the PATH its full path there. One that is not installed is skipped with a warning, and its files
go as they came. The `lib` folders go as they came.

## Steps of your own

A step runs a tool or a piece of code of yours on the temporary copy of the files that the deployment writes, after the
formatting. It is one fenced block: its first line names what runs and on which files.

````text
```shell InTS/**/*.ts
prettier --check FILES
```

```csharp InCS/**/*.cs
text.Replace("\t", "    ")
```
````

- What runs: `shell` (cmd on Windows, sh elsewhere), `cmd`, `sh`, `bash`, `pwsh`, `powershell`, or `csharp`.
- On which files: a mask of the path inside the received folder - `InCS/**/*.cs`, `**/*.{java,cs}`, `InTS/Browser/*` -
  or `re:` and a regular expression over the full path.
- A shell block is a script of its shell, run in the folder of the copy: one command a line. `FILES` is replaced with the
  files it selects, as many as a command line takes; `FILE_PATH` with each one, a run a file; with neither it runs once.
  `RECEIVED` is the folder of the copy.
- A `csharp` block is C# as you would paste it, the usual usings in place:
  - an expression - the new text of each file;
  - statements - `text`, `path`, `relative`, `language`, `host` at hand; set `text`, and the file is written;
  - code that names `files` runs once, with all the selected files, each with its `text`;
  - a class `Program` with `Main(string[] args)` is called with each file;
  - `#r "lib/My.dll"` references a library, its path from the folder of this file. To use a NuGet package, download it
    and reference its `.dll`.
- Steps run in the order they stand. A block inside another - an example in a ````text block, as here - does not run;
  `shell-off`, `csharp-off` switch a step off.

A block ```before runs once, before the formatters, in the folder of the copy. A block ```after runs once, after the
files are written, in the received folder. Both run in a shell as a step does (```after pwsh):

````text
```after
dotnet build "D:/MyProject/MyProject.csproj"
```
````

---

All of this in full: [Deployment and smart merge](https://github.com/AdHoc-Protocol/AdHoc-protocol/blob/main/MANUAL.md#deployment-and-smart-merge).
