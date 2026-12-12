IF OBJECT_ID(N'[Organization].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Organization') IS NULL EXEC(N'CREATE SCHEMA [Organization];');
    CREATE TABLE [Organization].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Organization') IS NULL EXEC(N'CREATE SCHEMA [Organization];');
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    CREATE TABLE [Organization].[Company] (
        [Company_ID] uniqueidentifier NOT NULL,
        [Company_Code] nvarchar(30) NOT NULL,
        [Company_Name] nvarchar(200) NOT NULL,
        [Company_Time_Zone] nvarchar(80) NOT NULL,
        [Company_Status] nvarchar(30) NOT NULL,
        [Company_Created_At] datetimeoffset NOT NULL,
        [Company_Created_By_User_ID] uniqueidentifier NULL,
        [Company_Updated_At] datetimeoffset NULL,
        [Company_Updated_By_User_ID] uniqueidentifier NULL,
        [Company_Row_Version] rowversion NOT NULL,
        CONSTRAINT [PK_Company] PRIMARY KEY ([Company_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    CREATE TABLE [Organization].[Branch] (
        [Branch_ID] uniqueidentifier NOT NULL,
        [Branch_Code] nvarchar(30) NOT NULL,
        [Branch_Name] nvarchar(200) NOT NULL,
        [Branch_Address] nvarchar(500) NULL,
        [Branch_Status] nvarchar(30) NOT NULL,
        [Branch_Created_At] datetimeoffset NOT NULL,
        [Branch_Created_By_User_ID] uniqueidentifier NULL,
        [Branch_Updated_At] datetimeoffset NULL,
        [Branch_Updated_By_User_ID] uniqueidentifier NULL,
        [Branch_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Branch] PRIMARY KEY ([Branch_ID]),
        CONSTRAINT [AK_Branch_Company_ID_Branch_ID] UNIQUE ([Company_ID], [Branch_ID]),
        CONSTRAINT [FK_Branch_Company_Company_ID] FOREIGN KEY ([Company_ID]) REFERENCES [Organization].[Company] ([Company_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    CREATE TABLE [Organization].[Department] (
        [Department_ID] uniqueidentifier NOT NULL,
        [Branch_ID] uniqueidentifier NULL,
        [Parent_Department_ID] uniqueidentifier NULL,
        [Department_Code] nvarchar(30) NOT NULL,
        [Department_Name] nvarchar(200) NOT NULL,
        [Department_Effective_From] date NOT NULL,
        [Department_Effective_To] date NULL,
        [Manager_Employee_ID] uniqueidentifier NULL,
        [Department_Status] nvarchar(30) NOT NULL,
        [Department_Created_At] datetimeoffset NOT NULL,
        [Department_Created_By_User_ID] uniqueidentifier NULL,
        [Department_Updated_At] datetimeoffset NULL,
        [Department_Updated_By_User_ID] uniqueidentifier NULL,
        [Department_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Department] PRIMARY KEY ([Department_ID]),
        CONSTRAINT [AK_Department_Company_ID_Department_ID] UNIQUE ([Company_ID], [Department_ID]),
        CONSTRAINT [FK_Department_Branch_Company_ID_Branch_ID] FOREIGN KEY ([Company_ID], [Branch_ID]) REFERENCES [Organization].[Branch] ([Company_ID], [Branch_ID]),
        CONSTRAINT [FK_Department_Company_Company_ID] FOREIGN KEY ([Company_ID]) REFERENCES [Organization].[Company] ([Company_ID]),
        CONSTRAINT [FK_Department_Department_Company_ID_Parent_Department_ID] FOREIGN KEY ([Company_ID], [Parent_Department_ID]) REFERENCES [Organization].[Department] ([Company_ID], [Department_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    CREATE TABLE [Organization].[Position] (
        [Position_ID] uniqueidentifier NOT NULL,
        [Department_ID] uniqueidentifier NOT NULL,
        [Position_Code] nvarchar(30) NOT NULL,
        [Position_Name] nvarchar(200) NOT NULL,
        [Position_Headcount] int NOT NULL,
        [Position_Description] nvarchar(max) NULL,
        [Position_Status] nvarchar(30) NOT NULL,
        [Position_Created_At] datetimeoffset NOT NULL,
        [Position_Created_By_User_ID] uniqueidentifier NULL,
        [Position_Updated_At] datetimeoffset NULL,
        [Position_Updated_By_User_ID] uniqueidentifier NULL,
        [Position_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Position] PRIMARY KEY ([Position_ID]),
        CONSTRAINT [FK_Position_Company_Company_ID] FOREIGN KEY ([Company_ID]) REFERENCES [Organization].[Company] ([Company_ID]),
        CONSTRAINT [FK_Position_Department_Company_ID_Department_ID] FOREIGN KEY ([Company_ID], [Department_ID]) REFERENCES [Organization].[Department] ([Company_ID], [Department_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Branch_Company_ID_Branch_Code] ON [Organization].[Branch] ([Company_ID], [Branch_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Company_Company_Code] ON [Organization].[Company] ([Company_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Department_Company_ID_Branch_ID] ON [Organization].[Department] ([Company_ID], [Branch_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Department_Company_ID_Department_Code] ON [Organization].[Department] ([Company_ID], [Department_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Department_Company_ID_Parent_Department_ID] ON [Organization].[Department] ([Company_ID], [Parent_Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Position_Company_ID_Department_ID] ON [Organization].[Position] ([Company_ID], [Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Position_Company_ID_Position_Code] ON [Organization].[Position] ([Company_ID], [Position_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110161204_InitialCreate'
)
BEGIN
    INSERT INTO [Organization].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261110161204_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128084913_BranchManager'
)
BEGIN
    CREATE TABLE [Organization].[Branch_Manager] (
        [Branch_Manager_ID] uniqueidentifier NOT NULL,
        [Branch_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NULL,
        [Branch_Manager_Created_At] datetimeoffset NOT NULL,
        [Branch_Manager_Created_By_User_ID] uniqueidentifier NULL,
        [Branch_Manager_Updated_At] datetimeoffset NULL,
        [Branch_Manager_Updated_By_User_ID] uniqueidentifier NULL,
        [Branch_Manager_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Branch_Manager] PRIMARY KEY ([Branch_Manager_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128084913_BranchManager'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Branch_Manager_Branch_ID] ON [Organization].[Branch_Manager] ([Branch_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128084913_BranchManager'
)
BEGIN
    CREATE INDEX [IX_Branch_Manager_Employee_ID] ON [Organization].[Branch_Manager] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128084913_BranchManager'
)
BEGIN
    INSERT INTO [Organization].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261128084913_BranchManager', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128150239_PositionLeadership'
)
BEGIN
    CREATE TABLE [Organization].[Position_Leadership] (
        [Position_Leadership_ID] uniqueidentifier NOT NULL,
        [Position_ID] uniqueidentifier NOT NULL,
        [Position_Leadership_Role] nvarchar(20) NULL,
        [Position_Leadership_Created_At] datetimeoffset NOT NULL,
        [Position_Leadership_Created_By_User_ID] uniqueidentifier NULL,
        [Position_Leadership_Updated_At] datetimeoffset NULL,
        [Position_Leadership_Updated_By_User_ID] uniqueidentifier NULL,
        [Position_Leadership_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Position_Leadership] PRIMARY KEY ([Position_Leadership_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128150239_PositionLeadership'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Position_Leadership_Position_ID] ON [Organization].[Position_Leadership] ([Position_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128150239_PositionLeadership'
)
BEGIN
    INSERT INTO [Organization].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261128150239_PositionLeadership', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055240_OrganizationChangePlan'
)
BEGIN
    CREATE TABLE [Organization].[Organization_Change_Plan] (
        [Organization_Change_Plan_ID] uniqueidentifier NOT NULL,
        [Department_ID] uniqueidentifier NOT NULL,
        [Organization_Change_Plan_Type] nvarchar(30) NOT NULL,
        [New_Parent_Department_ID] uniqueidentifier NULL,
        [Organization_Change_Plan_New_Name] nvarchar(200) NULL,
        [Organization_Change_Plan_Effective_Date] date NOT NULL,
        [Organization_Change_Plan_Reason] nvarchar(1000) NOT NULL,
        [Organization_Change_Plan_Status] nvarchar(30) NOT NULL,
        [Old_Parent_Department_ID] uniqueidentifier NULL,
        [Organization_Change_Plan_Old_Name] nvarchar(200) NULL,
        [Organization_Change_Plan_Applied_At] datetimeoffset NULL,
        [Organization_Change_Plan_Note] nvarchar(1000) NULL,
        [Organization_Change_Plan_Created_At] datetimeoffset NOT NULL,
        [Organization_Change_Plan_Created_By_User_ID] uniqueidentifier NULL,
        [Organization_Change_Plan_Updated_At] datetimeoffset NULL,
        [Organization_Change_Plan_Updated_By_User_ID] uniqueidentifier NULL,
        [Organization_Change_Plan_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Organization_Change_Plan] PRIMARY KEY ([Organization_Change_Plan_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055240_OrganizationChangePlan'
)
BEGIN
    CREATE INDEX [IX_Organization_Change_Plan_Company_ID_Organization_Change_Plan_Status_Organization_Change_Plan_Effective_Date] ON [Organization].[Organization_Change_Plan] ([Company_ID], [Organization_Change_Plan_Status], [Organization_Change_Plan_Effective_Date]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055240_OrganizationChangePlan'
)
BEGIN
    CREATE INDEX [IX_Organization_Change_Plan_Department_ID] ON [Organization].[Organization_Change_Plan] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055240_OrganizationChangePlan'
)
BEGIN
    CREATE INDEX [IX_Organization_Change_Plan_New_Parent_Department_ID] ON [Organization].[Organization_Change_Plan] ([New_Parent_Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055240_OrganizationChangePlan'
)
BEGIN
    CREATE INDEX [IX_Organization_Change_Plan_Old_Parent_Department_ID] ON [Organization].[Organization_Change_Plan] ([Old_Parent_Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Organization].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055240_OrganizationChangePlan'
)
BEGIN
    INSERT INTO [Organization].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261212055240_OrganizationChangePlan', N'10.0.15');
END;

COMMIT;
GO

