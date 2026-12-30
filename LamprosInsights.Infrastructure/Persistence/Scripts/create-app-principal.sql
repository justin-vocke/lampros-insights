/*
  create-app-principal.sql

  Purpose
    Creates the least-privilege SQL Server principal used by the "JobStore"
    connection (EF Core at runtime for app-owned tables: dbo.QueryJobs).
    See ADR 0006. This principal is separate from the read-only principal used
    for AI-generated SQL (create-readonly-principal.sql), which must never be
    granted access to QueryJobs.

  How to run (as an administrator, e.g. sysadmin or db_owner + ALTER ANY LOGIN),
  AFTER the EF Core migrations have created dbo.QueryJobs:
    sqlcmd -S <server> -E -i create-app-principal.sql -v DatabaseName="LamprosInsightsDb" AppPassword="<strong password>"
    Both variables (DatabaseName and AppPassword) are required.

  Running in SSMS: enable Query > SQLCMD Mode and supply both variables via
    :setvar lines at the very top of the query window. Do not save the password
    into the file (close without saving).

  Notes
    - The password must not contain a single quote (') or double quote ("), and
      must satisfy the Windows password policy because CHECK_POLICY = ON.
    - Idempotent: safe to re-run. GRANT/DENY statements are re-applied.
    - The password is never stored in this file. It is only applied when the
      login is first created; to rotate it use ALTER LOGIN separately.
    - Requires SQL Server mixed-mode authentication.
    - Every NEW app-owned table needs an explicit GRANT added below.
    - No grants on business tables (Customers, Orders, ...): the app principal
      cannot read them. DELETE is denied, so retention (LAM-94) needs another mechanism.
    - DENY does not apply to db_owner or sysadmin members. Never point the
      JobStore connection at such an account.
*/

SET NOCOUNT ON;
GO

-- Server-level login (created in master).
USE [master];
GO

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'lampros_app')
BEGIN
    CREATE LOGIN [lampros_app]
        WITH PASSWORD = N'$(AppPassword)',
             CHECK_POLICY = ON,
             DEFAULT_DATABASE = [$(DatabaseName)];
END
GO

USE [$(DatabaseName)];
GO

-- Database user mapped to the login.
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'lampros_app')
BEGIN
    CREATE USER [lampros_app] FOR LOGIN [lampros_app];
END
GO

-- Role holding all permissions.
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'lampros_app_role' AND type = 'R')
BEGIN
    CREATE ROLE [lampros_app_role];
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.database_role_members rm
    JOIN sys.database_principals r ON r.principal_id = rm.role_principal_id
    JOIN sys.database_principals m ON m.principal_id = rm.member_principal_id
    WHERE r.name = N'lampros_app_role' AND m.name = N'lampros_app')
BEGIN
    ALTER ROLE [lampros_app_role] ADD MEMBER [lampros_app];
END
GO

-- Allow-list: app-owned tables only.
GRANT SELECT, INSERT, UPDATE ON OBJECT::[dbo].[QueryJobs] TO [lampros_app_role];
GO

-- Defense in depth: explicit DENYs at database scope.
-- (DENY has no effect on db_owner / sysadmin members.)
DENY DELETE              TO [lampros_app_role];
DENY ALTER               TO [lampros_app_role];
DENY EXECUTE             TO [lampros_app_role];
DENY REFERENCES          TO [lampros_app_role];
DENY CREATE TABLE        TO [lampros_app_role];
DENY CREATE VIEW         TO [lampros_app_role];
DENY CREATE PROCEDURE    TO [lampros_app_role];
DENY CREATE FUNCTION     TO [lampros_app_role];
DENY CREATE SCHEMA       TO [lampros_app_role];
GO

PRINT 'App principal lampros_app configured.';
GO
