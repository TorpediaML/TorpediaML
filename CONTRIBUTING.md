# Contributing

Thank you for helping improve TorpediaML.

TorpediaML is a fan project. It is not affiliated with RocketWerkz Studios Limited, so do not send them
problems with a modded game or with TorpediaML.

## Where to start

- Report a reproducible bug through the [issue tracker](https://github.com/TorpediaML/TorpediaML/issues).
  Attach `TorpediaML.log`, and check it first for folder paths that carry your user name. See
  [Logs](README.md#logs).
- Open an issue before you start on a larger feature or a change to the mod API in `ITorpediaMod` and
  `ModContext`, because every code mod compiles against it.
- A problem with one mod goes to that mod's author, not here.

## Build and test

You need the .NET 10 SDK. The game does not have to be installed: without its assemblies in `refs`, the
loader compiles against `src/Torpedia.Stubs`. See [Build TorpediaML](README.md#build-torpediaml).

```
dotnet build
dotnet test
dotnet format --verify-no-changes
```

The checks on a pull request run the build and the tests on Linux.

## Code style

[`.editorconfig`](.editorconfig) holds the formatting and naming rules, and `dotnet format` applies them.

- Private fields, including `const` and `static` ones, are `_camelCase`.
- Leave no unused `using` directives.
- A comment says why the code is the way it is. It does not describe the change that put it there.
- A change in behaviour comes with a test in `tests`.
- Never commit the game's own files, such as the assemblies in `refs`.

## Pull requests

Keep each pull request focused on one problem.
Explain the change a player or a modder sees, the tests you ran, and any work that remains outside its scope.

If the change touches the launcher, the loader or the update, start the game through TorpediaML with it and
say in the pull request that you did, and on which of Windows and Linux.

Every pull request needs the approval of the owner named in [CODEOWNERS](.github/CODEOWNERS).

## AI tools

You can use AI tools, such as code assistants and chat models, for code, tests and documentation.

- **You are responsible for your pull request.** You understand the code that you submit, you can explain why
  it is there, and you work through the review.
- **You can say which tools you used.** It is not required, but one line in the pull request helps the review.
- **Test what you submit.** Run the tests, and try the change in the game.
- **Agree on large changes first.** A pull request that changes more than about 500 lines needs an issue that
  the maintainer agreed to, or a reason for its size in the pull request.

The maintainer closes a pull request without a review when its author does not respond to the review within
14 days, or when it shows that nobody ran or read it, such as a build that fails or a description that does not
match the change.

## Releases

Only the maintainer releases. A release starts from a tag that is the version number, such as `0.5.0`, with no
`v` in front, and the `Build and release` workflow publishes it. Leave the version in `Directory.Build.props`
alone unless the maintainer asks for the change.

## Licensing your contribution

By opening a pull request, you contribute your code and documentation under the repository's
[MIT License](LICENSE).
