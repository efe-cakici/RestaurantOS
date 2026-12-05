
<h1 align="center">RestaurantOS</h1>

<p align="center">
  <strong>Restaurant Management & Simulation System</strong>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Version-1.0.0-C99A60">
  <img src="https://img.shields.io/badge/C%23-WPF-512BD4">
  <img src="https://img.shields.io/badge/.NET-10-512BD4">
  <img src="https://img.shields.io/badge/Database-SQLite-003B57">
  <img src="https://img.shields.io/badge/Platform-Windows_x64-0078D4">
</p>

<p align="center">
  <strong>English</strong> |
  <a href="README_TR.md">Türkçe</a>
</p>

<p align="center">
  <img src="docs/screenshots/floorplan.png" width="100%" alt="RestaurantOS interactive floor plan">
</p>

<p align="center">
  <a href="https://github.com/efe-cakici/RestaurantOS/releases/tag/v1.0.0">
    <strong>Download RestaurantOS v1.0.0</strong>
  </a>
</p>

---

## About the Project

RestaurantOS is a desktop restaurant management and simulation
application developed using C#, WPF, .NET 10 and SQLite.

The application combines an interactive 2.5D restaurant
environment with order management, kitchen operations,
table lifecycle simulation, menu management and financial
analytics.

The project was developed to demonstrate desktop application
development, relational database management, software
architecture, simulation logic and user interface design.

## Key Features

- Interactive two-floor restaurant with 13 tables.
- Dynamic customer, waiter and cleaning staff animations.
- Four table states: Available, Preparing, Occupied and Cleaning.
- Order management for up to four guests per table.
- 72 menu items across four food and beverage categories.
- Sequential kitchen preparation and order queue management.
- Normal (1x) and fast (10x) preparation modes.
- Automated service and table lifecycle management.
- Active and reserve menu item management.
- Revenue, order and guest analytics.
- Persistent local data storage.
- Database backup, restore and simulation reset.
- Fully offline desktop application.

## Application Screenshots

<table>
  <tr>
    <td width="50%" align="center">
      <strong>New Order</strong><br>
      <img src="docs/screenshots/new-order.png" width="100%">
    </td>
    <td width="50%" align="center">
      <strong>Kitchen</strong><br>
      <img src="docs/screenshots/kitchen.png" width="100%">
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <strong>Menu Management</strong><br>
      <img src="docs/screenshots/menu-management.png" width="100%">
    </td>
    <td width="50%" align="center">
      <strong>Analytics</strong><br>
      <img src="docs/screenshots/analytics.png" width="100%">
    </td>
  </tr>
</table>

## Application Modules

| Module | Description |
|---|---|
| New Order | Table selection, guest configuration and individual product selection |
| Floor Plan | Interactive restaurant visualization and live table status tracking |
| Kitchen | Preparation progress, waiting queue and ready-for-service orders |
| Menu Management | Category-based active and reserve product management |
| Analytics | Revenue trends, order statistics, guest counts and best-selling products |
| Settings | Application preferences, database backup, restore and simulation reset |

## Technology Stack

| Technology | Purpose |
|---|---|
| C# | Application logic and simulation systems |
| WPF | Windows desktop application framework |
| XAML | Interface design and data binding |
| .NET 10 | Application runtime |
| SQLite | Embedded relational database |
| Microsoft.Data.Sqlite | Database connectivity |
| Visual Studio Code | Development environment |

## System Architecture

RestaurantOS uses a modular structure that separates
interface components, application services, data access
and simulation logic.

    RestaurantOS/
    ├── Assets/       # Visual resources and application assets
    ├── Controls/     # Custom interface controls
    ├── Data/         # Database initialization and seed data
    ├── Models/       # Application data models
    ├── Services/     # Business logic and simulation services
    ├── ViewModels/   # Presentation and state management
    ├── Views/        # Application interfaces
    └── docs/         # Project documentation and screenshots

### Database Management

- Embedded SQLite database.
- Relational data structures.
- Transaction-based order processing.
- Automatic database initialization.
- Database migrations and initial data seeding.
- Persistent simulation state.
- Backup and restoration functionality.

## Simulation Workflow

    Order Placement
          ↓
    Kitchen Queue
          ↓
    Order Preparation
          ↓
    Ready for Service
          ↓
    Waiter Delivery
          ↓
    Table Occupied
          ↓
    Table Cleaning
          ↓
    Table Available

The simulation coordinates kitchen preparation, waiter
delivery and table lifecycle operations while maintaining
persistent order and restaurant state.

## Testing & Validation

The project underwent automated and manual testing
during development.

| Test Category | Result |
|---|---|
| Database integrity and calculations | 11/11 passed |
| Order processing and kitchen operations | 10/10 passed |
| Simulation stress and persistence | 8/8 passed |

A total of 29 automated test groups passed during
pre-release development.

Stress testing included 390 placed orders, concurrent
table sessions, application restarts and 90 simulated days.

These results represent development-stage validation
and do not constitute exhaustive production testing.

## Download & Installation

### System Requirements

- Supported 64-bit Windows 10 or Windows 11.
- Intel or AMD x64 processor.
- No separate .NET SDK, SQL Server or SQLite installation
  required for normal use.

### Installation

1. Open the Releases section.
2. Download RestaurantOS_v1.0.0_win-x64.zip.
3. Extract the entire ZIP archive.
4. Double-click RestaurantOS.exe.

Keep RestaurantOS.exe and the Application folder
in the same directory.

Press F11 to toggle fullscreen mode.

Internet access is not required to run the application.

### Local Data

Application data is automatically saved under:

`%LOCALAPPDATA%\RestaurantOS\`

New Windows users start with a fresh simulation.

## Project Status

**Version:** 1.0.0

**Platform:** Windows x64

RestaurantOS is an educational and portfolio project.
It is not intended to function as a production payment
or point-of-sale system.

All screenshots show simulated restaurant data.
The application uses AI-generated visual assets.

## License

RestaurantOS is distributed under a custom Personal Use
and Source Inspection License.

Personal, non-commercial use and source-code inspection
are permitted under the terms of the license.

See [LICENSE.txt](LICENSE.txt) for full details.

Third-party components remain governed by their
respective licenses.

---

<p align="center">
  <strong>RestaurantOS</strong><br>
  Desktop Application Development · Database Management · Simulation
</p>
