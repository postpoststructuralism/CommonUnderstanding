IF DB_NAME() <> N'CommonUnderstanding'
    THROW 51000, 'Refusing to grant the app identity outside the new CommonUnderstanding database.', 1;

IF CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')) NOT LIKE N'sql-cu-central-7f31%'
    THROW 51001, 'Refusing to grant the app identity on a server other than the new East US server.', 1;

IF NOT EXISTS (
    SELECT 1 FROM sys.database_principals
    WHERE name = N'app-common-understanding-dev-bb19'
)
    CREATE USER [app-common-understanding-dev-bb19] FROM EXTERNAL PROVIDER;

IF NOT EXISTS (
    SELECT 1
    FROM sys.database_role_members drm
    JOIN sys.database_principals rolePrincipal ON drm.role_principal_id = rolePrincipal.principal_id
    JOIN sys.database_principals memberPrincipal ON drm.member_principal_id = memberPrincipal.principal_id
    WHERE rolePrincipal.name = N'db_datareader'
      AND memberPrincipal.name = N'app-common-understanding-dev-bb19'
)
    ALTER ROLE db_datareader ADD MEMBER [app-common-understanding-dev-bb19];

IF NOT EXISTS (
    SELECT 1
    FROM sys.database_role_members drm
    JOIN sys.database_principals rolePrincipal ON drm.role_principal_id = rolePrincipal.principal_id
    JOIN sys.database_principals memberPrincipal ON drm.member_principal_id = memberPrincipal.principal_id
    WHERE rolePrincipal.name = N'db_datawriter'
      AND memberPrincipal.name = N'app-common-understanding-dev-bb19'
)
    ALTER ROLE db_datawriter ADD MEMBER [app-common-understanding-dev-bb19];
