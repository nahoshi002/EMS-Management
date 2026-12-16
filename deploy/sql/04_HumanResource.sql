IF OBJECT_ID(N'[Human_Resource].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Human_Resource') IS NULL EXEC(N'CREATE SCHEMA [Human_Resource];');
    CREATE TABLE [Human_Resource].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110163713_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Human_Resource') IS NULL EXEC(N'CREATE SCHEMA [Human_Resource];');
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110163713_InitialCreate'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee] (
        [Employee_ID] uniqueidentifier NOT NULL,
        [Employee_Code] nvarchar(30) NOT NULL,
        [Employee_Name] nvarchar(200) NOT NULL,
        [Employee_Birth_Date] date NULL,
        [Employee_Email] nvarchar(320) NULL,
        [Employee_Phone] nvarchar(30) NULL,
        [Employee_Identity_Number] nvarchar(50) NULL,
        [Employee_Hire_Date] date NULL,
        [Employee_Status] nvarchar(30) NOT NULL,
        [Employee_Created_At] datetimeoffset NOT NULL,
        [Employee_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Updated_At] datetimeoffset NULL,
        [Employee_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee] PRIMARY KEY ([Employee_ID]),
        CONSTRAINT [AK_Employee_Company_ID_Employee_ID] UNIQUE ([Company_ID], [Employee_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110163713_InitialCreate'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Assignment] (
        [Employee_Assignment_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Position_ID] uniqueidentifier NOT NULL,
        [Department_ID] uniqueidentifier NOT NULL,
        [Employee_Assignment_Is_Primary] bit NOT NULL,
        [Employee_Assignment_Effective_From] date NOT NULL,
        [Employee_Assignment_Effective_To] date NULL,
        [Employee_Assignment_Created_At] datetimeoffset NOT NULL,
        [Employee_Assignment_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Assignment_Updated_At] datetimeoffset NULL,
        [Employee_Assignment_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Assignment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Assignment] PRIMARY KEY ([Employee_Assignment_ID]),
        CONSTRAINT [FK_Employee_Assignment_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110163713_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Employee_Company_ID_Employee_Code] ON [Human_Resource].[Employee] ([Company_ID], [Employee_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110163713_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Employee_Assignment_Company_ID_Employee_ID] ON [Human_Resource].[Employee_Assignment] ([Company_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110163713_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Employee_Assignment_Department_ID] ON [Human_Resource].[Employee_Assignment] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110163713_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Employee_Assignment_Employee_ID_Employee_Assignment_Effective_From] ON [Human_Resource].[Employee_Assignment] ([Employee_ID], [Employee_Assignment_Effective_From]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110163713_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Employee_Assignment_Position_ID] ON [Human_Resource].[Employee_Assignment] ([Position_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261110163713_InitialCreate'
)
BEGIN
    INSERT INTO [Human_Resource].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261110163713_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE TABLE [Human_Resource].[Credential_Type] (
        [Credential_Type_ID] uniqueidentifier NOT NULL,
        [Credential_Type_Code] nvarchar(30) NOT NULL,
        [Credential_Type_Name] nvarchar(200) NOT NULL,
        [Credential_Type_Expiry_Required] bit NOT NULL,
        [Credential_Type_Status] nvarchar(30) NOT NULL,
        [Credential_Type_Created_At] datetimeoffset NOT NULL,
        [Credential_Type_Created_By_User_ID] uniqueidentifier NULL,
        [Credential_Type_Updated_At] datetimeoffset NULL,
        [Credential_Type_Updated_By_User_ID] uniqueidentifier NULL,
        [Credential_Type_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Credential_Type] PRIMARY KEY ([Credential_Type_ID]),
        CONSTRAINT [AK_Credential_Type_Company_ID_Credential_Type_ID] UNIQUE ([Company_ID], [Credential_Type_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Contract] (
        [Employee_Contract_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Parent_Contract_ID] uniqueidentifier NULL,
        [Employee_Contract_Number] nvarchar(80) NOT NULL,
        [Employee_Contract_Type] nvarchar(50) NOT NULL,
        [Employee_Contract_Effective_From] date NOT NULL,
        [Employee_Contract_Effective_To] date NULL,
        [Document_ID] uniqueidentifier NULL,
        [Employee_Contract_Status] nvarchar(30) NOT NULL,
        [Employee_Contract_Created_At] datetimeoffset NOT NULL,
        [Employee_Contract_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Contract_Updated_At] datetimeoffset NULL,
        [Employee_Contract_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Contract_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Contract] PRIMARY KEY ([Employee_Contract_ID]),
        CONSTRAINT [AK_Employee_Contract_Company_ID_Employee_Contract_ID] UNIQUE ([Company_ID], [Employee_Contract_ID]),
        CONSTRAINT [FK_Employee_Contract_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID]),
        CONSTRAINT [FK_Employee_Contract_Employee_Contract_Company_ID_Parent_Contract_ID] FOREIGN KEY ([Company_ID], [Parent_Contract_ID]) REFERENCES [Human_Resource].[Employee_Contract] ([Company_ID], [Employee_Contract_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Decision] (
        [Employee_Decision_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Employee_Decision_Type] nvarchar(50) NOT NULL,
        [Employee_Decision_Number] nvarchar(80) NOT NULL,
        [Employee_Decision_Effective_Date] date NOT NULL,
        [Document_ID] uniqueidentifier NULL,
        [Employee_Decision_Status] nvarchar(30) NOT NULL,
        [Employee_Decision_Created_At] datetimeoffset NOT NULL,
        [Employee_Decision_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Decision_Updated_At] datetimeoffset NULL,
        [Employee_Decision_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Decision_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Decision] PRIMARY KEY ([Employee_Decision_ID]),
        CONSTRAINT [FK_Employee_Decision_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Evaluation] (
        [Employee_Evaluation_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Employee_Evaluation_Period] nvarchar(50) NOT NULL,
        [Evaluator_User_ID] uniqueidentifier NOT NULL,
        [Employee_Evaluation_Result] nvarchar(max) NULL,
        [Employee_Evaluation_Status] nvarchar(30) NOT NULL,
        [Employee_Evaluation_Created_At] datetimeoffset NOT NULL,
        [Employee_Evaluation_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Evaluation_Updated_At] datetimeoffset NULL,
        [Employee_Evaluation_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Evaluation_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Evaluation] PRIMARY KEY ([Employee_Evaluation_ID]),
        CONSTRAINT [FK_Employee_Evaluation_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE TABLE [Human_Resource].[Offboarding_Task] (
        [Offboarding_Task_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Owner_User_ID] uniqueidentifier NOT NULL,
        [Offboarding_Task_Type] nvarchar(50) NOT NULL,
        [Offboarding_Task_Due_Date] date NULL,
        [Offboarding_Task_Status] nvarchar(30) NOT NULL,
        [Evidence_Document_ID] uniqueidentifier NULL,
        [Offboarding_Task_Created_At] datetimeoffset NOT NULL,
        [Offboarding_Task_Created_By_User_ID] uniqueidentifier NULL,
        [Offboarding_Task_Updated_At] datetimeoffset NULL,
        [Offboarding_Task_Updated_By_User_ID] uniqueidentifier NULL,
        [Offboarding_Task_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Offboarding_Task] PRIMARY KEY ([Offboarding_Task_ID]),
        CONSTRAINT [FK_Offboarding_Task_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Credential] (
        [Employee_Credential_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Credential_Type_ID] uniqueidentifier NOT NULL,
        [Employee_Credential_Number] nvarchar(150) NOT NULL,
        [Employee_Credential_Issuer] nvarchar(300) NOT NULL,
        [Employee_Credential_Valid_From] date NOT NULL,
        [Employee_Credential_Valid_To] date NULL,
        [Employee_Credential_No_Expiry] bit NOT NULL,
        [Employee_Credential_Verification_Status] nvarchar(30) NOT NULL,
        [Document_ID] uniqueidentifier NULL,
        [Employee_Credential_Created_At] datetimeoffset NOT NULL,
        [Employee_Credential_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Credential_Updated_At] datetimeoffset NULL,
        [Employee_Credential_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Credential_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Credential] PRIMARY KEY ([Employee_Credential_ID]),
        CONSTRAINT [AK_Employee_Credential_Company_ID_Employee_Credential_ID] UNIQUE ([Company_ID], [Employee_Credential_ID]),
        CONSTRAINT [FK_Employee_Credential_Credential_Type_Company_ID_Credential_Type_ID] FOREIGN KEY ([Company_ID], [Credential_Type_ID]) REFERENCES [Human_Resource].[Credential_Type] ([Company_ID], [Credential_Type_ID]),
        CONSTRAINT [FK_Employee_Credential_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE TABLE [Human_Resource].[Position_Requirement] (
        [Position_Requirement_ID] uniqueidentifier NOT NULL,
        [Position_ID] uniqueidentifier NOT NULL,
        [Credential_Type_ID] uniqueidentifier NOT NULL,
        [Position_Requirement_Version_Number] int NOT NULL,
        [Position_Requirement_Effective_From] date NOT NULL,
        [Position_Requirement_Effective_To] date NULL,
        [Position_Requirement_Created_At] datetimeoffset NOT NULL,
        [Position_Requirement_Created_By_User_ID] uniqueidentifier NULL,
        [Position_Requirement_Updated_At] datetimeoffset NULL,
        [Position_Requirement_Updated_By_User_ID] uniqueidentifier NULL,
        [Position_Requirement_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Position_Requirement] PRIMARY KEY ([Position_Requirement_ID]),
        CONSTRAINT [FK_Position_Requirement_Credential_Type_Company_ID_Credential_Type_ID] FOREIGN KEY ([Company_ID], [Credential_Type_ID]) REFERENCES [Human_Resource].[Credential_Type] ([Company_ID], [Credential_Type_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Credential_Renewal] (
        [Employee_Credential_Renewal_ID] uniqueidentifier NOT NULL,
        [Previous_Credential_ID] uniqueidentifier NOT NULL,
        [Renewed_Credential_ID] uniqueidentifier NOT NULL,
        [Employee_Credential_Renewal_Created_At] datetimeoffset NOT NULL,
        [Employee_Credential_Renewal_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Credential_Renewal_Updated_At] datetimeoffset NULL,
        [Employee_Credential_Renewal_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Credential_Renewal_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Credential_Renewal] PRIMARY KEY ([Employee_Credential_Renewal_ID]),
        CONSTRAINT [FK_Employee_Credential_Renewal_Employee_Credential_Company_ID_Previous_Credential_ID] FOREIGN KEY ([Company_ID], [Previous_Credential_ID]) REFERENCES [Human_Resource].[Employee_Credential] ([Company_ID], [Employee_Credential_ID]),
        CONSTRAINT [FK_Employee_Credential_Renewal_Employee_Credential_Company_ID_Renewed_Credential_ID] FOREIGN KEY ([Company_ID], [Renewed_Credential_ID]) REFERENCES [Human_Resource].[Employee_Credential] ([Company_ID], [Employee_Credential_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Credential_Verification] (
        [Employee_Credential_Verification_ID] uniqueidentifier NOT NULL,
        [Employee_Credential_ID] uniqueidentifier NOT NULL,
        [Verifier_User_ID] uniqueidentifier NOT NULL,
        [Employee_Credential_Verification_Conclusion] nvarchar(30) NOT NULL,
        [Employee_Credential_Verification_Basis] nvarchar(1000) NOT NULL,
        [Employee_Credential_Verification_Verified_At] datetimeoffset NOT NULL,
        [Employee_Credential_Verification_Created_At] datetimeoffset NOT NULL,
        [Employee_Credential_Verification_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Credential_Verification_Updated_At] datetimeoffset NULL,
        [Employee_Credential_Verification_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Credential_Verification_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Credential_Verification] PRIMARY KEY ([Employee_Credential_Verification_ID]),
        CONSTRAINT [FK_Employee_Credential_Verification_Employee_Credential_Company_ID_Employee_Credential_ID] FOREIGN KEY ([Company_ID], [Employee_Credential_ID]) REFERENCES [Human_Resource].[Employee_Credential] ([Company_ID], [Employee_Credential_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Credential_Type_Company_ID_Credential_Type_Code] ON [Human_Resource].[Credential_Type] ([Company_ID], [Credential_Type_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Contract_Company_ID_Employee_ID] ON [Human_Resource].[Employee_Contract] ([Company_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Contract_Company_ID_Parent_Contract_ID] ON [Human_Resource].[Employee_Contract] ([Company_ID], [Parent_Contract_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Contract_Document_ID] ON [Human_Resource].[Employee_Contract] ([Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Credential_Company_ID_Credential_Type_ID] ON [Human_Resource].[Employee_Credential] ([Company_ID], [Credential_Type_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Credential_Company_ID_Employee_ID] ON [Human_Resource].[Employee_Credential] ([Company_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Credential_Document_ID] ON [Human_Resource].[Employee_Credential] ([Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Credential_Employee_Credential_Valid_To] ON [Human_Resource].[Employee_Credential] ([Employee_Credential_Valid_To]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Credential_Employee_ID_Credential_Type_ID] ON [Human_Resource].[Employee_Credential] ([Employee_ID], [Credential_Type_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Employee_Credential_Renewal_Company_ID_Previous_Credential_ID] ON [Human_Resource].[Employee_Credential_Renewal] ([Company_ID], [Previous_Credential_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Credential_Renewal_Company_ID_Renewed_Credential_ID] ON [Human_Resource].[Employee_Credential_Renewal] ([Company_ID], [Renewed_Credential_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Credential_Verification_Company_ID_Employee_Credential_ID] ON [Human_Resource].[Employee_Credential_Verification] ([Company_ID], [Employee_Credential_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Credential_Verification_Verifier_User_ID] ON [Human_Resource].[Employee_Credential_Verification] ([Verifier_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Decision_Company_ID_Employee_ID] ON [Human_Resource].[Employee_Decision] ([Company_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Decision_Document_ID] ON [Human_Resource].[Employee_Decision] ([Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Evaluation_Company_ID_Employee_ID] ON [Human_Resource].[Employee_Evaluation] ([Company_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Evaluation_Employee_ID_Employee_Evaluation_Period] ON [Human_Resource].[Employee_Evaluation] ([Employee_ID], [Employee_Evaluation_Period]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Employee_Evaluation_Evaluator_User_ID] ON [Human_Resource].[Employee_Evaluation] ([Evaluator_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Offboarding_Task_Company_ID_Employee_ID] ON [Human_Resource].[Offboarding_Task] ([Company_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Offboarding_Task_Evidence_Document_ID] ON [Human_Resource].[Offboarding_Task] ([Evidence_Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Offboarding_Task_Owner_User_ID] ON [Human_Resource].[Offboarding_Task] ([Owner_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Position_Requirement_Company_ID_Credential_Type_ID] ON [Human_Resource].[Position_Requirement] ([Company_ID], [Credential_Type_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Position_Requirement_Company_ID_Position_ID_Credential_Type_ID_Position_Requirement_Version_Number] ON [Human_Resource].[Position_Requirement] ([Company_ID], [Position_ID], [Credential_Type_ID], [Position_Requirement_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    CREATE INDEX [IX_Position_Requirement_Position_ID] ON [Human_Resource].[Position_Requirement] ([Position_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112084203_PersonnelAndCredentials'
)
BEGIN
    INSERT INTO [Human_Resource].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112084203_PersonnelAndCredentials', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    ALTER TABLE [Human_Resource].[Employee_Evaluation] ADD CONSTRAINT [AK_Employee_Evaluation_Company_ID_Employee_Evaluation_ID] UNIQUE ([Company_ID], [Employee_Evaluation_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    ALTER TABLE [Human_Resource].[Employee_Decision] ADD CONSTRAINT [AK_Employee_Decision_Company_ID_Employee_Decision_ID] UNIQUE ([Company_ID], [Employee_Decision_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Probation] (
        [Employee_Probation_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Mentor_User_ID] uniqueidentifier NOT NULL,
        [Employee_Probation_Start_Date] date NOT NULL,
        [Employee_Probation_Planned_End_Date] date NOT NULL,
        [Employee_Probation_Status] nvarchar(30) NOT NULL,
        [Employee_Evaluation_ID] uniqueidentifier NULL,
        [Employee_Decision_ID] uniqueidentifier NULL,
        [Employee_Probation_Created_At] datetimeoffset NOT NULL,
        [Employee_Probation_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Probation_Updated_At] datetimeoffset NULL,
        [Employee_Probation_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Probation_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Probation] PRIMARY KEY ([Employee_Probation_ID]),
        CONSTRAINT [AK_Employee_Probation_Company_ID_Employee_Probation_ID] UNIQUE ([Company_ID], [Employee_Probation_ID]),
        CONSTRAINT [FK_Employee_Probation_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID]),
        CONSTRAINT [FK_Employee_Probation_Employee_Decision_Company_ID_Employee_Decision_ID] FOREIGN KEY ([Company_ID], [Employee_Decision_ID]) REFERENCES [Human_Resource].[Employee_Decision] ([Company_ID], [Employee_Decision_ID]),
        CONSTRAINT [FK_Employee_Probation_Employee_Evaluation_Company_ID_Employee_Evaluation_ID] FOREIGN KEY ([Company_ID], [Employee_Evaluation_ID]) REFERENCES [Human_Resource].[Employee_Evaluation] ([Company_ID], [Employee_Evaluation_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    CREATE TABLE [Human_Resource].[Onboarding_Task] (
        [Onboarding_Task_ID] uniqueidentifier NOT NULL,
        [Employee_Probation_ID] uniqueidentifier NOT NULL,
        [Owner_User_ID] uniqueidentifier NOT NULL,
        [Onboarding_Task_Type] nvarchar(50) NOT NULL,
        [Onboarding_Task_Due_Date] date NULL,
        [Onboarding_Task_Status] nvarchar(30) NOT NULL,
        [Evidence_Document_ID] uniqueidentifier NULL,
        [Onboarding_Task_Created_At] datetimeoffset NOT NULL,
        [Onboarding_Task_Created_By_User_ID] uniqueidentifier NULL,
        [Onboarding_Task_Updated_At] datetimeoffset NULL,
        [Onboarding_Task_Updated_By_User_ID] uniqueidentifier NULL,
        [Onboarding_Task_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Onboarding_Task] PRIMARY KEY ([Onboarding_Task_ID]),
        CONSTRAINT [FK_Onboarding_Task_Employee_Probation_Company_ID_Employee_Probation_ID] FOREIGN KEY ([Company_ID], [Employee_Probation_ID]) REFERENCES [Human_Resource].[Employee_Probation] ([Company_ID], [Employee_Probation_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    CREATE INDEX [IX_Employee_Probation_Company_ID_Employee_Decision_ID] ON [Human_Resource].[Employee_Probation] ([Company_ID], [Employee_Decision_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    CREATE INDEX [IX_Employee_Probation_Company_ID_Employee_Evaluation_ID] ON [Human_Resource].[Employee_Probation] ([Company_ID], [Employee_Evaluation_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    CREATE INDEX [IX_Employee_Probation_Company_ID_Employee_ID] ON [Human_Resource].[Employee_Probation] ([Company_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    CREATE INDEX [IX_Employee_Probation_Mentor_User_ID] ON [Human_Resource].[Employee_Probation] ([Mentor_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    CREATE INDEX [IX_Onboarding_Task_Company_ID_Employee_Probation_ID] ON [Human_Resource].[Onboarding_Task] ([Company_ID], [Employee_Probation_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    CREATE INDEX [IX_Onboarding_Task_Evidence_Document_ID] ON [Human_Resource].[Onboarding_Task] ([Evidence_Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    CREATE INDEX [IX_Onboarding_Task_Owner_User_ID] ON [Human_Resource].[Onboarding_Task] ([Owner_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113134850_EmployeeProbation'
)
BEGIN
    INSERT INTO [Human_Resource].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261113134850_EmployeeProbation', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113161650_EmployeeChangeRequest'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Change_Request] (
        [Employee_Change_Request_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Employee_Change_Request_Changes] nvarchar(max) NOT NULL,
        [Employee_Change_Request_Reason] nvarchar(1000) NOT NULL,
        [Evidence_Document_Version_ID] uniqueidentifier NULL,
        [Employee_Change_Request_Status] nvarchar(30) NOT NULL,
        [Employee_Change_Request_Created_At] datetimeoffset NOT NULL,
        [Employee_Change_Request_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Change_Request_Updated_At] datetimeoffset NULL,
        [Employee_Change_Request_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Change_Request_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Change_Request] PRIMARY KEY ([Employee_Change_Request_ID]),
        CONSTRAINT [FK_Employee_Change_Request_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113161650_EmployeeChangeRequest'
)
BEGIN
    CREATE INDEX [IX_Employee_Change_Request_Company_ID_Employee_ID] ON [Human_Resource].[Employee_Change_Request] ([Company_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113161650_EmployeeChangeRequest'
)
BEGIN
    CREATE INDEX [IX_Employee_Change_Request_Evidence_Document_Version_ID] ON [Human_Resource].[Employee_Change_Request] ([Evidence_Document_Version_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261113161650_EmployeeChangeRequest'
)
BEGIN
    INSERT INTO [Human_Resource].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261113161650_EmployeeChangeRequest', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114085344_EmployeePhotos'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Photo] (
        [Employee_Photo_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Employee_Photo_Storage_Key] nvarchar(200) NOT NULL,
        [Employee_Photo_Content_Type] nvarchar(50) NOT NULL,
        [Employee_Photo_Size_Bytes] int NOT NULL,
        [Employee_Photo_Status] nvarchar(30) NOT NULL,
        [Employee_Photo_Note] nvarchar(500) NULL,
        [Employee_Photo_Created_At] datetimeoffset NOT NULL,
        [Employee_Photo_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Photo_Updated_At] datetimeoffset NULL,
        [Employee_Photo_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Photo_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Photo] PRIMARY KEY ([Employee_Photo_ID]),
        CONSTRAINT [FK_Employee_Photo_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114085344_EmployeePhotos'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Employee_Photo_Company_ID_Employee_ID] ON [Human_Resource].[Employee_Photo] ([Company_ID], [Employee_ID]) WHERE [Employee_Photo_Status] = N''Active''');
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114085344_EmployeePhotos'
)
BEGIN
    INSERT INTO [Human_Resource].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114085344_EmployeePhotos', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206052440_IdentityCheck'
)
BEGIN
    ALTER TABLE [Human_Resource].[Employee_Change_Request] ADD CONSTRAINT [AK_Employee_Change_Request_Company_ID_Employee_Change_Request_ID] UNIQUE ([Company_ID], [Employee_Change_Request_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206052440_IdentityCheck'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Identity_Check] (
        [Employee_Identity_Check_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Employee_Change_Request_ID] uniqueidentifier NOT NULL,
        [Employee_Identity_Check_Source] nvarchar(20) NOT NULL,
        [Employee_Identity_Check_Qr_Raw] nvarchar(2000) NULL,
        [Employee_Identity_Check_Number] nvarchar(20) NULL,
        [Employee_Identity_Check_Old_Number] nvarchar(20) NULL,
        [Employee_Identity_Check_Name] nvarchar(200) NULL,
        [Employee_Identity_Check_Birth_Date] date NULL,
        [Employee_Identity_Check_Sex] nvarchar(20) NULL,
        [Employee_Identity_Check_Address] nvarchar(500) NULL,
        [Employee_Identity_Check_Issue_Date] date NULL,
        [Employee_Identity_Check_Front_Key] nvarchar(400) NOT NULL,
        [Employee_Identity_Check_Back_Key] nvarchar(400) NOT NULL,
        [Employee_Identity_Check_Status] nvarchar(30) NOT NULL,
        [Employee_Identity_Check_Verified_At] datetimeoffset NULL,
        [Employee_Identity_Check_Created_At] datetimeoffset NOT NULL,
        [Employee_Identity_Check_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Identity_Check_Updated_At] datetimeoffset NULL,
        [Employee_Identity_Check_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Identity_Check_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Identity_Check] PRIMARY KEY ([Employee_Identity_Check_ID]),
        CONSTRAINT [FK_Employee_Identity_Check_Employee_Change_Request_Company_ID_Employee_Change_Request_ID] FOREIGN KEY ([Company_ID], [Employee_Change_Request_ID]) REFERENCES [Human_Resource].[Employee_Change_Request] ([Company_ID], [Employee_Change_Request_ID]),
        CONSTRAINT [FK_Employee_Identity_Check_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206052440_IdentityCheck'
)
BEGIN
    CREATE INDEX [IX_Employee_Identity_Check_Company_ID_Employee_Change_Request_ID] ON [Human_Resource].[Employee_Identity_Check] ([Company_ID], [Employee_Change_Request_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206052440_IdentityCheck'
)
BEGIN
    CREATE INDEX [IX_Employee_Identity_Check_Company_ID_Employee_ID_Employee_Identity_Check_Status] ON [Human_Resource].[Employee_Identity_Check] ([Company_ID], [Employee_ID], [Employee_Identity_Check_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206052440_IdentityCheck'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Employee_Identity_Check_Employee_Change_Request_ID] ON [Human_Resource].[Employee_Identity_Check] ([Employee_Change_Request_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206052440_IdentityCheck'
)
BEGIN
    INSERT INTO [Human_Resource].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206052440_IdentityCheck', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073100_BankAccount'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Bank_Account] (
        [Employee_Bank_Account_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Employee_Change_Request_ID] uniqueidentifier NOT NULL,
        [Employee_Bank_Account_Bank_Code] nvarchar(20) NOT NULL,
        [Employee_Bank_Account_Number] nvarchar(30) NOT NULL,
        [Employee_Bank_Account_Holder_Name] nvarchar(200) NOT NULL,
        [Employee_Bank_Account_Name_Matches] bit NOT NULL,
        [Employee_Bank_Account_Name_Check] nvarchar(30) NOT NULL,
        [Employee_Bank_Account_Bank_Holder_Name] nvarchar(200) NULL,
        [Employee_Bank_Account_Status] nvarchar(30) NOT NULL,
        [Employee_Bank_Account_Activated_At] datetimeoffset NULL,
        [Employee_Bank_Account_Deactivated_At] datetimeoffset NULL,
        [Employee_Bank_Account_Created_At] datetimeoffset NOT NULL,
        [Employee_Bank_Account_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Bank_Account_Updated_At] datetimeoffset NULL,
        [Employee_Bank_Account_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Bank_Account_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Bank_Account] PRIMARY KEY ([Employee_Bank_Account_ID]),
        CONSTRAINT [FK_Employee_Bank_Account_Employee_Change_Request_Company_ID_Employee_Change_Request_ID] FOREIGN KEY ([Company_ID], [Employee_Change_Request_ID]) REFERENCES [Human_Resource].[Employee_Change_Request] ([Company_ID], [Employee_Change_Request_ID]),
        CONSTRAINT [FK_Employee_Bank_Account_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073100_BankAccount'
)
BEGIN
    CREATE INDEX [IX_Employee_Bank_Account_Company_ID_Employee_Change_Request_ID] ON [Human_Resource].[Employee_Bank_Account] ([Company_ID], [Employee_Change_Request_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073100_BankAccount'
)
BEGIN
    CREATE INDEX [IX_Employee_Bank_Account_Company_ID_Employee_ID_Employee_Bank_Account_Status] ON [Human_Resource].[Employee_Bank_Account] ([Company_ID], [Employee_ID], [Employee_Bank_Account_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073100_BankAccount'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Employee_Bank_Account_Employee_Change_Request_ID] ON [Human_Resource].[Employee_Bank_Account] ([Employee_Change_Request_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073100_BankAccount'
)
BEGIN
    INSERT INTO [Human_Resource].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206073100_BankAccount', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055252_HiringTasksAndOffboardingClosure'
)
BEGIN
    CREATE TABLE [Human_Resource].[Employee_Hiring_Task] (
        [Employee_Hiring_Task_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Owner_User_ID] uniqueidentifier NOT NULL,
        [Employee_Hiring_Task_Type] nvarchar(30) NOT NULL,
        [Employee_Hiring_Task_Due_Date] date NULL,
        [Employee_Hiring_Task_Status] nvarchar(30) NOT NULL,
        [Evidence_Document_ID] uniqueidentifier NULL,
        [Employee_Hiring_Task_Created_At] datetimeoffset NOT NULL,
        [Employee_Hiring_Task_Created_By_User_ID] uniqueidentifier NULL,
        [Employee_Hiring_Task_Updated_At] datetimeoffset NULL,
        [Employee_Hiring_Task_Updated_By_User_ID] uniqueidentifier NULL,
        [Employee_Hiring_Task_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Employee_Hiring_Task] PRIMARY KEY ([Employee_Hiring_Task_ID]),
        CONSTRAINT [FK_Employee_Hiring_Task_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055252_HiringTasksAndOffboardingClosure'
)
BEGIN
    CREATE TABLE [Human_Resource].[Offboarding_Closure] (
        [Offboarding_Closure_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Employee_Decision_ID] uniqueidentifier NOT NULL,
        [Offboarding_Closure_Closed_At] datetimeoffset NOT NULL,
        [Offboarding_Closure_Note] nvarchar(1000) NULL,
        [Offboarding_Closure_Created_At] datetimeoffset NOT NULL,
        [Offboarding_Closure_Created_By_User_ID] uniqueidentifier NULL,
        [Offboarding_Closure_Updated_At] datetimeoffset NULL,
        [Offboarding_Closure_Updated_By_User_ID] uniqueidentifier NULL,
        [Offboarding_Closure_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Offboarding_Closure] PRIMARY KEY ([Offboarding_Closure_ID]),
        CONSTRAINT [FK_Offboarding_Closure_Employee_Company_ID_Employee_ID] FOREIGN KEY ([Company_ID], [Employee_ID]) REFERENCES [Human_Resource].[Employee] ([Company_ID], [Employee_ID]),
        CONSTRAINT [FK_Offboarding_Closure_Employee_Decision_Company_ID_Employee_Decision_ID] FOREIGN KEY ([Company_ID], [Employee_Decision_ID]) REFERENCES [Human_Resource].[Employee_Decision] ([Company_ID], [Employee_Decision_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055252_HiringTasksAndOffboardingClosure'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Employee_Hiring_Task_Company_ID_Employee_ID_Employee_Hiring_Task_Type] ON [Human_Resource].[Employee_Hiring_Task] ([Company_ID], [Employee_ID], [Employee_Hiring_Task_Type]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055252_HiringTasksAndOffboardingClosure'
)
BEGIN
    CREATE INDEX [IX_Employee_Hiring_Task_Company_ID_Owner_User_ID_Employee_Hiring_Task_Status] ON [Human_Resource].[Employee_Hiring_Task] ([Company_ID], [Owner_User_ID], [Employee_Hiring_Task_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055252_HiringTasksAndOffboardingClosure'
)
BEGIN
    CREATE INDEX [IX_Employee_Hiring_Task_Evidence_Document_ID] ON [Human_Resource].[Employee_Hiring_Task] ([Evidence_Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055252_HiringTasksAndOffboardingClosure'
)
BEGIN
    CREATE INDEX [IX_Employee_Hiring_Task_Owner_User_ID] ON [Human_Resource].[Employee_Hiring_Task] ([Owner_User_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055252_HiringTasksAndOffboardingClosure'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Offboarding_Closure_Company_ID_Employee_Decision_ID] ON [Human_Resource].[Offboarding_Closure] ([Company_ID], [Employee_Decision_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055252_HiringTasksAndOffboardingClosure'
)
BEGIN
    CREATE INDEX [IX_Offboarding_Closure_Company_ID_Employee_ID] ON [Human_Resource].[Offboarding_Closure] ([Company_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Human_Resource].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055252_HiringTasksAndOffboardingClosure'
)
BEGIN
    INSERT INTO [Human_Resource].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261212055252_HiringTasksAndOffboardingClosure', N'10.0.15');
END;

COMMIT;
GO

