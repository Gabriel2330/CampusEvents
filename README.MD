# Campus Events Management System

CampusEvents is the Campus Events Management System (CEMS) project for COMP2052. It uses ASP.NET Core MVC and Razor views. The current `/Events` page shows a temporary preview of **Student Research Showcase** at the Student Center. `EventsController.Index` passes the title to the view as a string, and an xUnit test checks the returned view result and its model.

## Project structure

| Path | Contents |
| --- | --- |
| `CampusEvents.slnx` | Solution containing the web app and test project |
| `src/CampusEvents/` | ASP.NET Core MVC web app, startup configuration, and launch profiles |
| `src/CampusEvents/Controllers/` | Home and Events controllers |
| `src/CampusEvents/Models/` | Error view model |
| `src/CampusEvents/Views/` | Razor views for Home and Events, shared layout, and error view |
| `src/CampusEvents/wwwroot/` | Static CSS, JavaScript, and favicon |
| `tests/CampusEvents.Tests/` | xUnit project containing `EventsControllerTests.cs` |
| `RTM.MD` | SRS traceability and Lesson 01 verification results |

## Requirements

- Git to clone the repository.
- The .NET 10 SDK to restore, build, test, and run the solution. Both projects target `net10.0`. Run `dotnet --version` to check the active SDK.

## Run locally

Run these commands in order from a terminal.

```sh
git clone --branch lesson-01 https://github.com/Gabriel2330/CampusEvents.git
cd CampusEvents
dotnet restore CampusEvents.slnx
dotnet build CampusEvents.slnx
dotnet test CampusEvents.slnx
dotnet run --project src/CampusEvents/CampusEvents.csproj --launch-profile http
```

Open [http://localhost:5026/Events](http://localhost:5026/Events) to view the event preview. The `http` launch profile configures this local address. Press `Ctrl+C` to stop the app.
