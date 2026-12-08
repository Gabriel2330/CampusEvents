# Automated result for the positive capacity constraint

[EventPersistenceTests](../../tests/CampusEvents.Tests/EventPersistenceTests.cs) exercises the SQL Server check constraint `CK_Events_CapacityPositive`, defined as `[Capacity] > 0` in the [EF Core model](../../src/CampusEvents/Data/ApplicationDbContext.cs) and created by the [initial migration](../../src/CampusEvents/Migrations/20261208031615_InitialCreate.cs).

## Arrange, Act, and Assert

1. **Arrange.** Create a disposable database with `IsolatedSqlServerDatabase` and apply the existing migrations. Open the test connection and compare both its configured catalog and SQL Server's `DB_NAME()` with the exact generated name. Add an event with valid category and organizer relationships, an end time one hour after its start, and `Capacity = 0`.
2. **Act.** Call `SaveChangesAsync()` so EF Core sends the insert to SQL Server.
3. **Assert.** Expect a `DbUpdateException` wrapping a `SqlException`. Require a SQL Server error numbered 547 that names `CK_Events_CapacityPositive` and verify that the Events table remains empty. Change the capacity to 1, save again, and query the stored value to verify that SQL Server accepts the smallest positive integer.

## Observed result

The test passed against SQL Server. Its verified database was `CemsL02Test_0f01e943af8d4a099ef298fe4993b5b1`. The test output recorded rejection of capacity 0 with error 547 for `CK_Events_CapacityPositive` and acceptance of capacity 1.

`dotnet build` succeeded with zero errors and two `NU1900` warnings because NuGet's vulnerability data endpoint was unavailable. The subsequent `dotnet test --no-build` run passed all nine tests.

## Controller validation and complementary migration scenario

Controller validation can reject invalid input before a write and return feedback to the caller. The current [EventsController](../../src/CampusEvents/Controllers/EventsController.cs) exposes read actions. This test writes through EF Core directly, demonstrating that SQL Server enforces the rule for writes that bypass MVC as well.

The exercised migration path starts with an empty database and installs the constraint through `InitialCreate`. A complementary migration scenario would start with a database from an earlier schema that allowed zero capacity, insert a zero-capacity row, and apply a later migration that adds the check with validation of existing data. SQL Server should reject that migration until the invalid data is resolved. The current migration creates the table with the check already in place, and the automated run covered the fresh database and subsequent inserts.

## Safe cleanup

[IsolatedSqlServerDatabase](../../tests/CampusEvents.Tests/IsolatedSqlServerDatabase.cs) verifies the generated name before issuing `CREATE DATABASE` and checks the configured catalog and `DB_NAME()` before applying migrations. The fixture only attempts cleanup after its own create succeeds. Before deleting, it compares the configured catalog with the exact name it created. The test uses `await using` to dispose of its fixture even if an assertion fails. A read-only query against `sys.databases` after the suite found zero databases with the `CemsL02Test_` prefix. The suite used only those disposable databases for application data.
