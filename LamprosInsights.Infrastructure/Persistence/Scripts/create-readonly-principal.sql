/*
  create-readonly-principal.sql

  Purpose
    Creates the least-privilege SQL Server principal used by the
    "AnalyticsReadOnly" connection (AI-generated SQL execution and schema
    discovery). Database permissions are the final defense behind SqlValidator.

  How to run (as an administrator, e.g. sysadmin or db_owner + ALTER ANY LOGIN):
    sqlcmd -S <server> -E -i create-readonly-principal.sql -v DatabaseName="LamprosInsightsDb" ReadOnlyPassword="<strong password>"
    Both variables (DatabaseName and ReadOnlyPassword) are required.

  Running in SSMS: enable Query > SQLCMD Mode and supply both variables via
    :setvar lines at the very top of the query window. Do not save the password
    into the file (close without saving).

  Notes
    - The password must not contain a single quote (') or double quote ("), and
      must satisfy the Windows password policy because CHECK_POLICY = ON.
    - Idempotent: safe to re-run. GRANT/DENY statements are re-applied.
    - The password is never stored in this file. It is only applied when the
      login is first created; to rotate it use ALTER LOGIN separately.
    - Requires SQL Server mixed-mode authentication (see docs/database/read-only-principal.md).
    - Every NEW business table needs an explicit GRANT SELECT added below.
    - AnalyticsQueries and __EFMigrationsHistory are intentionally NOT granted.
    - DENY does not apply to db_owner or sysadmin members. Never point the
      AnalyticsReadOnly connection at such an account.
*/

SET NOCOUNT ON;
GO

-- Server-level login (created in master).
USE [master];
GO

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'lampros_query_reader')
BEGIN
    CREATE LOGIN [lampros_query_reader]
        WITH PASSWORD = N'$(ReadOnlyPassword)',
             CHECK_POLICY = ON,
             DEFAULT_DATABASE = [$(DatabaseName)];
END
GO

USE [$(DatabaseName)];
GO

-- Database user mapped to the login.
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'lampros_query_reader')
BEGIN
    CREATE USER [lampros_query_reader] FOR LOGIN [lampros_query_reader];
END
GO

-- Role holding all permissions.
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'lampros_query_reader_role' AND type = 'R')
BEGIN
    CREATE ROLE [lampros_query_reader_role];
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.database_role_members rm
    JOIN sys.database_principals r ON r.principal_id = rm.role_principal_id
    JOIN sys.database_principals m ON m.principal_id = rm.member_principal_id
    WHERE r.name = N'lampros_query_reader_role' AND m.name = N'lampros_query_reader')
BEGIN
    ALTER ROLE [lampros_query_reader_role] ADD MEMBER [lampros_query_reader];
END
GO

-- Allow-list: SELECT on business tables only (not db_datareader).
GRANT SELECT ON OBJECT::[dbo].[Customers]  TO [lampros_query_reader_role];
GRANT SELECT ON OBJECT::[dbo].[Orders]     TO [lampros_query_reader_role];
GRANT SELECT ON OBJECT::[dbo].[OrderItems] TO [lampros_query_reader_role];
GRANT SELECT ON OBJECT::[dbo].[Invoices]   TO [lampros_query_reader_role];
GRANT SELECT ON OBJECT::[dbo].[Payments]   TO [lampros_query_reader_role];
GRANT SELECT ON OBJECT::[dbo].[Products]   TO [lampros_query_reader_role];
GRANT SELECT ON OBJECT::[dbo].[Regions]    TO [lampros_query_reader_role];
GRANT SELECT ON OBJECT::[dbo].[SalesReps]  TO [lampros_query_reader_role];
GO

-- Defense in depth: explicit DENYs at database scope.
-- (DENY has no effect on db_owner / sysadmin members.)
DENY INSERT              TO [lampros_query_reader_role];
DENY UPDATE              TO [lampros_query_reader_role];
DENY DELETE              TO [lampros_query_reader_role];
DENY ALTER               TO [lampros_query_reader_role];
DENY EXECUTE             TO [lampros_query_reader_role];
DENY REFERENCES          TO [lampros_query_reader_role];
DENY CREATE TABLE        TO [lampros_query_reader_role];
DENY CREATE VIEW         TO [lampros_query_reader_role];
DENY CREATE PROCEDURE    TO [lampros_query_reader_role];
DENY CREATE FUNCTION     TO [lampros_query_reader_role];
DENY CREATE SCHEMA       TO [lampros_query_reader_role];
GO

PRINT 'Read-only principal lampros_query_reader configured.';
GO
