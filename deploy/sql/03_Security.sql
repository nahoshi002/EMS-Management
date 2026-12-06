IF OBJECT_ID(N'[Security].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Security') IS NULL EXEC(N'CREATE SCHEMA [Security];');
    CREATE TABLE [Security].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Security') IS NULL EXEC(N'CREATE SCHEMA [Security];');
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE TABLE [Security].[Permission] (
        [Permission_ID] uniqueidentifier NOT NULL,
        [Permission_Code] nvarchar(100) NOT NULL,
        [Permission_Resource] nvarchar(100) NOT NULL,
        [Permission_Action] nvarchar(50) NOT NULL,
        [Permission_Sensitive_Field] nvarchar(100) NULL,
        [Permission_Created_At] datetimeoffset NOT NULL,
        [Permission_Created_By_User_ID] uniqueidentifier NULL,
        [Permission_Updated_At] datetimeoffset NULL,
        [Permission_Updated_By_User_ID] uniqueidentifier NULL,
        [Permission_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Permission] PRIMARY KEY ([Permission_ID]),
        CONSTRAINT [AK_Permission_Company_ID_Permission_ID] UNIQUE ([Company_ID], [Permission_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE TABLE [Security].[Role] (
        [Role_ID] uniqueidentifier NOT NULL,
        [Role_Code] nvarchar(50) NOT NULL,
        [Role_Name] nvarchar(200) NOT NULL,
        [Role_Status] nvarchar(30) NOT NULL,
        [Role_Created_At] datetimeoffset NOT NULL,
        [Role_Created_By_User_ID] uniqueidentifier NULL,
        [Role_Updated_At] datetimeoffset NULL,
        [Role_Updated_By_User_ID] uniqueidentifier NULL,
        [Role_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Role] PRIMARY KEY ([Role_ID]),
        CONSTRAINT [AK_Role_Company_ID_Role_ID] UNIQUE ([Company_ID], [Role_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE TABLE [Security].[User] (
        [User_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NULL,
        [User_Login_Name] nvarchar(200) NOT NULL,
        [User_Identity_Subject] nvarchar(300) NULL,
        [User_Type] nvarchar(30) NOT NULL,
        [User_Status] nvarchar(30) NOT NULL,
        [User_Created_At] datetimeoffset NOT NULL,
        [User_Created_By_User_ID] uniqueidentifier NULL,
        [User_Updated_At] datetimeoffset NULL,
        [User_Updated_By_User_ID] uniqueidentifier NULL,
        [User_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_User] PRIMARY KEY ([User_ID]),
        CONSTRAINT [AK_User_Company_ID_User_ID] UNIQUE ([Company_ID], [User_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE TABLE [Security].[Role_Permission] (
        [Role_Permission_ID] uniqueidentifier NOT NULL,
        [Role_ID] uniqueidentifier NOT NULL,
        [Permission_ID] uniqueidentifier NOT NULL,
        [Role_Permission_Scope_Policy] nvarchar(100) NOT NULL,
        [Role_Permission_Created_At] datetimeoffset NOT NULL,
        [Role_Permission_Created_By_User_ID] uniqueidentifier NULL,
        [Role_Permission_Updated_At] datetimeoffset NULL,
        [Role_Permission_Updated_By_User_ID] uniqueidentifier NULL,
        [Role_Permission_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Role_Permission] PRIMARY KEY ([Role_Permission_ID]),
        CONSTRAINT [FK_Role_Permission_Permission_Company_ID_Permission_ID] FOREIGN KEY ([Company_ID], [Permission_ID]) REFERENCES [Security].[Permission] ([Company_ID], [Permission_ID]),
        CONSTRAINT [FK_Role_Permission_Role_Company_ID_Role_ID] FOREIGN KEY ([Company_ID], [Role_ID]) REFERENCES [Security].[Role] ([Company_ID], [Role_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE TABLE [Security].[Session_Revocation] (
        [Session_Revocation_ID] uniqueidentifier NOT NULL,
        [User_ID] uniqueidentifier NOT NULL,
        [Session_Revocation_Revoked_At] datetimeoffset NOT NULL,
        [Session_Revocation_Reason] nvarchar(500) NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        [Session_Revocation_Created_At] datetimeoffset NOT NULL,
        [Session_Revocation_Created_By_User_ID] uniqueidentifier NULL,
        CONSTRAINT [PK_Session_Revocation] PRIMARY KEY ([Session_Revocation_ID]),
        CONSTRAINT [FK_Session_Revocation_User_Company_ID_User_ID] FOREIGN KEY ([Company_ID], [User_ID]) REFERENCES [Security].[User] ([Company_ID], [User_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE TABLE [Security].[User_Role] (
        [User_Role_ID] uniqueidentifier NOT NULL,
        [User_ID] uniqueidentifier NOT NULL,
        [Role_ID] uniqueidentifier NOT NULL,
        [User_Role_Scope_Type] nvarchar(30) NOT NULL,
        [User_Role_Scope_ID] uniqueidentifier NULL,
        [User_Role_Effective_From] datetimeoffset NOT NULL,
        [User_Role_Effective_To] datetimeoffset NULL,
        [User_Role_Created_At] datetimeoffset NOT NULL,
        [User_Role_Created_By_User_ID] uniqueidentifier NULL,
        [User_Role_Updated_At] datetimeoffset NULL,
        [User_Role_Updated_By_User_ID] uniqueidentifier NULL,
        [User_Role_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_User_Role] PRIMARY KEY ([User_Role_ID]),
        CONSTRAINT [FK_User_Role_Role_Company_ID_Role_ID] FOREIGN KEY ([Company_ID], [Role_ID]) REFERENCES [Security].[Role] ([Company_ID], [Role_ID]),
        CONSTRAINT [FK_User_Role_User_Company_ID_User_ID] FOREIGN KEY ([Company_ID], [User_ID]) REFERENCES [Security].[User] ([Company_ID], [User_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Permission_Company_ID_Permission_Code] ON [Security].[Permission] ([Company_ID], [Permission_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Role_Company_ID_Role_Code] ON [Security].[Role] ([Company_ID], [Role_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Role_Permission_Company_ID_Permission_ID] ON [Security].[Role_Permission] ([Company_ID], [Permission_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Role_Permission_Company_ID_Role_ID_Permission_ID] ON [Security].[Role_Permission] ([Company_ID], [Role_ID], [Permission_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Session_Revocation_Company_ID_User_ID] ON [Security].[Session_Revocation] ([Company_ID], [User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Session_Revocation_User_ID_Session_Revocation_Revoked_At] ON [Security].[Session_Revocation] ([User_ID], [Session_Revocation_Revoked_At]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_User_Company_ID_Employee_ID] ON [Security].[User] ([Company_ID], [Employee_ID]) WHERE [Employee_ID] IS NOT NULL AND [User_Status] = N''Active''');
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_User_Company_ID_User_Login_Name] ON [Security].[User] ([Company_ID], [User_Login_Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_User_Role_Company_ID_Role_ID] ON [Security].[User_Role] ([Company_ID], [Role_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_User_Role_Company_ID_User_ID] ON [Security].[User_Role] ([Company_ID], [User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_User_Role_User_ID_User_Role_Effective_From] ON [Security].[User_Role] ([User_ID], [User_Role_Effective_From]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161210_InitialCreate'
)
BEGIN
    INSERT INTO [Security].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261110161210_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111012044_AddDelegation'
)
BEGIN
    CREATE TABLE [Security].[Delegation] (
        [Delegation_ID] uniqueidentifier NOT NULL,
        [From_User_ID] uniqueidentifier NOT NULL,
        [To_User_ID] uniqueidentifier NOT NULL,
        [Delegation_Scope_Type] nvarchar(50) NOT NULL,
        [Delegation_Effective_From] datetimeoffset NOT NULL,
        [Delegation_Effective_To] datetimeoffset NOT NULL,
        [Delegation_Status] nvarchar(30) NOT NULL,
        [Delegation_Created_At] datetimeoffset NOT NULL,
        [Delegation_Created_By_User_ID] uniqueidentifier NULL,
        [Delegation_Updated_At] datetimeoffset NULL,
        [Delegation_Updated_By_User_ID] uniqueidentifier NULL,
        [Delegation_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Delegation] PRIMARY KEY ([Delegation_ID]),
        CONSTRAINT [FK_Delegation_User_Company_ID_From_User_ID] FOREIGN KEY ([Company_ID], [From_User_ID]) REFERENCES [Security].[User] ([Company_ID], [User_ID]),
        CONSTRAINT [FK_Delegation_User_Company_ID_To_User_ID] FOREIGN KEY ([Company_ID], [To_User_ID]) REFERENCES [Security].[User] ([Company_ID], [User_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111012044_AddDelegation'
)
BEGIN
    CREATE INDEX [IX_Delegation_Company_ID_From_User_ID] ON [Security].[Delegation] ([Company_ID], [From_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111012044_AddDelegation'
)
BEGIN
    CREATE INDEX [IX_Delegation_Company_ID_To_User_ID] ON [Security].[Delegation] ([Company_ID], [To_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111012044_AddDelegation'
)
BEGIN
    CREATE INDEX [IX_Delegation_To_User_ID_From_User_ID_Delegation_Effective_From] ON [Security].[Delegation] ([To_User_ID], [From_User_ID], [Delegation_Effective_From]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111012044_AddDelegation'
)
BEGIN
    INSERT INTO [Security].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111012044_AddDelegation', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121185918_UserCredentials'
)
BEGIN
    CREATE TABLE [Security].[User_Credential] (
        [User_Credential_ID] uniqueidentifier NOT NULL,
        [User_ID] uniqueidentifier NOT NULL,
        [User_Credential_Password_Hash] nvarchar(500) NOT NULL,
        [User_Credential_Password_Changed_At] datetimeoffset NOT NULL,
        [User_Credential_Must_Change] bit NOT NULL,
        [User_Credential_Failed_Count] int NOT NULL,
        [User_Credential_Lock_Level] int NOT NULL,
        [User_Credential_Locked_Until] datetimeoffset NULL,
        [User_Credential_Last_Failed_At] datetimeoffset NULL,
        [User_Credential_Last_Login_At] datetimeoffset NULL,
        [User_Credential_Created_At] datetimeoffset NOT NULL,
        [User_Credential_Created_By_User_ID] uniqueidentifier NULL,
        [User_Credential_Updated_At] datetimeoffset NULL,
        [User_Credential_Updated_By_User_ID] uniqueidentifier NULL,
        [User_Credential_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_User_Credential] PRIMARY KEY ([User_Credential_ID]),
        CONSTRAINT [FK_User_Credential_User_Company_ID_User_ID] FOREIGN KEY ([Company_ID], [User_ID]) REFERENCES [Security].[User] ([Company_ID], [User_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121185918_UserCredentials'
)
BEGIN
    CREATE UNIQUE INDEX [IX_User_Credential_Company_ID_User_ID] ON [Security].[User_Credential] ([Company_ID], [User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121185918_UserCredentials'
)
BEGIN
    CREATE INDEX [IX_User_Credential_User_ID] ON [Security].[User_Credential] ([User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121185918_UserCredentials'
)
BEGIN
    INSERT INTO [Security].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261121185918_UserCredentials', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129155048_UserPreferences'
)
BEGIN
    CREATE TABLE [Security].[User_Preference] (
        [User_Preference_ID] uniqueidentifier NOT NULL,
        [User_ID] uniqueidentifier NOT NULL,
        [User_Preference_Language] nvarchar(10) NOT NULL,
        [User_Preference_Created_At] datetimeoffset NOT NULL,
        [User_Preference_Created_By_User_ID] uniqueidentifier NULL,
        [User_Preference_Updated_At] datetimeoffset NULL,
        [User_Preference_Updated_By_User_ID] uniqueidentifier NULL,
        [User_Preference_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_User_Preference] PRIMARY KEY ([User_Preference_ID]),
        CONSTRAINT [FK_User_Preference_User_Company_ID_User_ID] FOREIGN KEY ([Company_ID], [User_ID]) REFERENCES [Security].[User] ([Company_ID], [User_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129155048_UserPreferences'
)
BEGIN
    CREATE UNIQUE INDEX [IX_User_Preference_Company_ID_User_ID] ON [Security].[User_Preference] ([Company_ID], [User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129155048_UserPreferences'
)
BEGIN
    CREATE INDEX [IX_User_Preference_User_ID] ON [Security].[User_Preference] ([User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129155048_UserPreferences'
)
BEGIN
    INSERT INTO [Security].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261129155048_UserPreferences', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206003146_UserPreferenceTheme'
)
BEGIN
    ALTER TABLE [Security].[User_Preference] ADD [User_Preference_Theme] nvarchar(10) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206003146_UserPreferenceTheme'
)
BEGIN
    INSERT INTO [Security].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206003146_UserPreferenceTheme', N'10.0.15');
END;

COMMIT;
GO

