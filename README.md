<p align="center">
  <img src="docs/kenshimo-header.png" alt="KenshiMO" width="100%">
</p>

# KenshiMO

The game client of [KenshiMO](https://kenshimo.com), a fan-made MMO for Kenshi: one world, shared with other players, that keeps going when you log
off. The alpha is not open yet; you can sign up on the site, which also has a [guide](https://kenshimo.com/guia).

**You need your own copy of [Kenshi](https://lofigames.com/).** No game files are included here or in the installers.

## Built on MeitouClient

This is a modified version of [MeitouClient](https://github.com/VlcekM/MeitouClient), a reimplementation of Kenshi's engine in C# by VlcekM and its
[contributors](https://github.com/VlcekM/MeitouClient/graphs/contributors). Nearly everything here is their work. If you want to play Kenshi on your
own, with friends or with mods, go there.

KenshiMO starts from v0.57.0 (commit `9614fd64c`) and has been changed since 2026-12-29:

- The title is a map, and its main button enters KenshiMO's server. Single player is still there.
- Own loading screens, guide, connection meter, installer and updates.
- What our server's rules need from the engine: who may attack whom, building only on your own land, a contracts tab.
- Players join through the Steam network, so nobody sees anyone else's IP address.
- Meitou's feedback button is gone: please don't send them reports about KenshiMO.

`git diff 9614fd64c` shows every change. The rest of the documentation is Meitou's: [docs](docs/README.md).

## Build and run

It needs the .NET SDK in [global.json](global.json) and an installed copy of Kenshi.

```sh
dotnet build -c Release src/Meitou.Game
dotnet test tests/Meitou.Tests -c Release --filter 'Category!=Slow&Category!=Bench'
```

The game is then `MeitouClient` in `src/Meitou.Game/bin/Release/net11.0`. It looks for Kenshi by itself; `KENSHI_PATH` tells it where to look.
A build of your own enters a server on this machine: the address is in [kenshimo.json](assets/kenshimo/kenshimo.json).

## Bugs and security

Write in the forum at [kenshimo.com](https://kenshimo.com). For a cheat or a security hole, please write to contacto@kenshimo.com instead of
telling everyone.

## License

GPL-3.0-or-later ([LICENSE](LICENSE)), with Meitou's additional permission for NVIDIA DLSS ([LICENSE-EXCEPTION.md](LICENSE-EXCEPTION.md)).
Third parties: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

KenshiMO is a fan project, not affiliated with Lo-Fi Games or with MeitouClient. Kenshi belongs to Lo-Fi Games.
