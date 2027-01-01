# Wortwirbel

A word-finding game for friends who play together over a phone call, in German and English. ASP.NET Core (.NET 10) with SignalR; the browser side is plain HTML, CSS and JavaScript without a build step.

1. Someone opens a room and sends the link (or the 4-letter code). The host picks the letters (German or English), the board (4 × 4 or 5 × 5), the minimum word length and the time.
2. The round starts after a 5-second countdown at the same moment for everyone: each browser measures how far its clock is off from the server's, so a wrong clock on a phone doesn't matter.
3. Everyone traces words across neighbouring letters (drag, tap one after another, or type). Words aren't checked against a dictionary, only that they can be traced on the board.
4. When the time is up, everyone sees all words. Tapping a word shows it on the board with a link to look it up (Duden for German, Merriam-Webster for English). Words found by more than one player are struck. Every player can vote against a word, and everyone sees who did. A word doesn't count if the majority of the players who didn't find it are against it, or if its finder strikes it. Points: 3–4 letters 1, 5 letters 2, 6 letters 3, 7 letters 5, 8 or more 11.
5. The next round starts with the same settings as soon as every connected player clicked "Bereit"; points add up over the rounds. The host can go back to the lobby instead to change the settings.

## Run locally

```
dotnet run --project Source/Wortwirbel.Web
```

To try it with two players on one computer, open one tab on `http://localhost:5190` and the other on `http://127.0.0.1:5190`: tabs on the same address share the saved seat in the room.

## Tests

```
dotnet test
```

The tests in `Tests/Wortwirbel.Web.Tests` use TUnit and aweXpect. Game rules are tested on `Room` with a `FakeTimeProvider`; integration tests host the app and play with real SignalR clients over long polling.

## How it works

- **Rooms live in memory** (`Hubs/RoomRegistry.cs`). A restart of the app, or IIS recycling an idle app pool, ends every running game; the browsers then return to the start page. Rooms without connected players are removed after an hour.
- **Rejoining:** each browser keeps its room code and player id in `localStorage`, so a reload or a lost connection puts the player back into the same round with their words. A player can be connected in several tabs or devices at once, and keeps their color until they leave the room.
- **Privacy:** the page loads nothing from other hosts (the SignalR client is in `wwwroot/lib/signalr`), and the server stores nothing on disk.

## Deployment

Every push to `main` builds, tests and uploads the app by FTPS to the IONOS Windows hosting package, like CJC.

- **Before the first deploy:** create the subdomain `wortwirbel.grox.at` with its own folder on the webspace, an FTP user whose root is that folder, and the repository secrets `FTP_USERNAME` and `FTP_PASSWORD`. Adjust the domain in `.htaccess` if it changes.
- **Out-of-process hosting:** an IONOS package has only one IIS application pool, so the app runs out-of-process like the other apps on it.
- **Transports:** SignalR uses WebSockets where IIS allows them and otherwise falls back to Server-Sent Events or long polling, which is enough for this game.
- **Zero-touch update:** the deploy uploads `app_offline.htm` first, so IIS stops the app and releases its files, and removes it after the upload.
