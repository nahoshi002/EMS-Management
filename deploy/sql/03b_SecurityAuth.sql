IF OBJECT_ID(N'[Security].[__EFMigrationsHistory_Auth]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Security') IS NULL EXEC(N'CREATE SCHEMA [Security];');
    CREATE TABLE [Security].[__EFMigrationsHistory_Auth] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory_Auth] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    IF SCHEMA_ID(N'Security') IS NULL EXEC(N'CREATE SCHEMA [Security];');
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    CREATE TABLE [Security].[OIDC_Application] (
        [Id] nvarchar(450) NOT NULL,
        [ApplicationType] nvarchar(50) NULL,
        [ClientId] nvarchar(100) NULL,
        [ClientSecret] nvarchar(max) NULL,
        [ClientType] nvarchar(50) NULL,
        [ConcurrencyToken] nvarchar(50) NULL,
        [ConsentType] nvarchar(50) NULL,
        [DisplayName] nvarchar(max) NULL,
        [DisplayNames] nvarchar(max) NULL,
        [JsonWebKeySet] nvarchar(max) NULL,
        [Permissions] nvarchar(max) NULL,
        [PostLogoutRedirectUris] nvarchar(max) NULL,
        [Properties] nvarchar(max) NULL,
        [RedirectUris] nvarchar(max) NULL,
        [Requirements] nvarchar(max) NULL,
        [Settings] nvarchar(max) NULL,
        CONSTRAINT [PK_OIDC_Application] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    CREATE TABLE [Security].[OIDC_Scope] (
        [Id] nvarchar(450) NOT NULL,
        [ConcurrencyToken] nvarchar(50) NULL,
        [Description] nvarchar(max) NULL,
        [Descriptions] nvarchar(max) NULL,
        [DisplayName] nvarchar(max) NULL,
        [DisplayNames] nvarchar(max) NULL,
        [Name] nvarchar(200) NULL,
        [Properties] nvarchar(max) NULL,
        [Resources] nvarchar(max) NULL,
        CONSTRAINT [PK_OIDC_Scope] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    CREATE TABLE [Security].[OIDC_Authorization] (
        [Id] nvarchar(450) NOT NULL,
        [ApplicationId] nvarchar(450) NULL,
        [ConcurrencyToken] nvarchar(50) NULL,
        [CreationDate] datetime2 NULL,
        [Properties] nvarchar(max) NULL,
        [Scopes] nvarchar(max) NULL,
        [Status] nvarchar(50) NULL,
        [Subject] nvarchar(400) NULL,
        [Type] nvarchar(50) NULL,
        CONSTRAINT [PK_OIDC_Authorization] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_OIDC_Authorization_OIDC_Application_ApplicationId] FOREIGN KEY ([ApplicationId]) REFERENCES [Security].[OIDC_Application] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    CREATE TABLE [Security].[OIDC_Token] (
        [Id] nvarchar(450) NOT NULL,
        [ApplicationId] nvarchar(450) NULL,
        [AuthorizationId] nvarchar(450) NULL,
        [ConcurrencyToken] nvarchar(50) NULL,
        [CreationDate] datetime2 NULL,
        [ExpirationDate] datetime2 NULL,
        [Payload] nvarchar(max) NULL,
        [Properties] nvarchar(max) NULL,
        [RedemptionDate] datetime2 NULL,
        [ReferenceId] nvarchar(100) NULL,
        [Status] nvarchar(50) NULL,
        [Subject] nvarchar(400) NULL,
        [Type] nvarchar(150) NULL,
        CONSTRAINT [PK_OIDC_Token] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_OIDC_Token_OIDC_Application_ApplicationId] FOREIGN KEY ([ApplicationId]) REFERENCES [Security].[OIDC_Application] ([Id]),
        CONSTRAINT [FK_OIDC_Token_OIDC_Authorization_AuthorizationId] FOREIGN KEY ([AuthorizationId]) REFERENCES [Security].[OIDC_Authorization] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_OIDC_Application_ClientId] ON [Security].[OIDC_Application] ([ClientId]) WHERE [ClientId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    CREATE INDEX [IX_OIDC_Authorization_ApplicationId_Status_Subject_Type] ON [Security].[OIDC_Authorization] ([ApplicationId], [Status], [Subject], [Type]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_OIDC_Scope_Name] ON [Security].[OIDC_Scope] ([Name]) WHERE [Name] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    CREATE INDEX [IX_OIDC_Token_ApplicationId_Status_Subject_Type] ON [Security].[OIDC_Token] ([ApplicationId], [Status], [Subject], [Type]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    CREATE INDEX [IX_OIDC_Token_AuthorizationId] ON [Security].[OIDC_Token] ([AuthorizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_OIDC_Token_ReferenceId] ON [Security].[OIDC_Token] ([ReferenceId]) WHERE [ReferenceId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [Security].[__EFMigrationsHistory_Auth]
    WHERE [MigrationId] = N'20261121191447_OidcServer'
)
BEGIN
    INSERT INTO [Security].[__EFMigrationsHistory_Auth] ([MigrationId], [ProductVersion])
    VALUES (N'20261121191447_OidcServer', N'10.0.15');
END;

COMMIT;
GO

