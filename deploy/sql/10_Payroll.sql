IF OBJECT_ID(N'[Payroll].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Payroll') IS NULL EXEC(N'CREATE SCHEMA [Payroll];');
    CREATE TABLE [Payroll].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Payroll') IS NULL EXEC(N'CREATE SCHEMA [Payroll];');
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE TABLE [Payroll].[Salary_Policy] (
        [Salary_Policy_ID] uniqueidentifier NOT NULL,
        [Salary_Policy_Code] nvarchar(30) NOT NULL,
        [Salary_Policy_Version_Number] int NOT NULL,
        [Salary_Policy_Effective_From] date NOT NULL,
        [Salary_Policy_Effective_To] date NULL,
        [Salary_Policy_Formula_Definition] nvarchar(max) NOT NULL,
        [Salary_Policy_Status] nvarchar(30) NOT NULL,
        [Salary_Policy_Created_At] datetimeoffset NOT NULL,
        [Salary_Policy_Created_By_User_ID] uniqueidentifier NULL,
        [Salary_Policy_Updated_At] datetimeoffset NULL,
        [Salary_Policy_Updated_By_User_ID] uniqueidentifier NULL,
        [Salary_Policy_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Salary_Policy] PRIMARY KEY ([Salary_Policy_ID]),
        CONSTRAINT [AK_Salary_Policy_Company_ID_Salary_Policy_ID] UNIQUE ([Company_ID], [Salary_Policy_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE TABLE [Payroll].[Payroll_Period] (
        [Payroll_Period_ID] uniqueidentifier NOT NULL,
        [Attendance_Period_ID] uniqueidentifier NOT NULL,
        [Salary_Policy_ID] uniqueidentifier NOT NULL,
        [Payroll_Period_Code] nvarchar(30) NOT NULL,
        [Payroll_Period_Version_Number] int NOT NULL,
        [Payroll_Period_Status] nvarchar(30) NOT NULL,
        [Payroll_Period_Created_At] datetimeoffset NOT NULL,
        [Payroll_Period_Created_By_User_ID] uniqueidentifier NULL,
        [Payroll_Period_Updated_At] datetimeoffset NULL,
        [Payroll_Period_Updated_By_User_ID] uniqueidentifier NULL,
        [Payroll_Period_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Payroll_Period] PRIMARY KEY ([Payroll_Period_ID]),
        CONSTRAINT [AK_Payroll_Period_Company_ID_Payroll_Period_ID] UNIQUE ([Company_ID], [Payroll_Period_ID]),
        CONSTRAINT [FK_Payroll_Period_Salary_Policy_Company_ID_Salary_Policy_ID] FOREIGN KEY ([Company_ID], [Salary_Policy_ID]) REFERENCES [Payroll].[Salary_Policy] ([Company_ID], [Salary_Policy_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE TABLE [Payroll].[Payment_Batch] (
        [Payment_Batch_ID] uniqueidentifier NOT NULL,
        [Payroll_Period_ID] uniqueidentifier NOT NULL,
        [Payment_Batch_Number] nvarchar(50) NOT NULL,
        [Payment_Batch_Status] nvarchar(30) NOT NULL,
        [Payment_Batch_Reconciled_At] datetimeoffset NULL,
        [Payment_Batch_Created_At] datetimeoffset NOT NULL,
        [Payment_Batch_Created_By_User_ID] uniqueidentifier NULL,
        [Payment_Batch_Updated_At] datetimeoffset NULL,
        [Payment_Batch_Updated_By_User_ID] uniqueidentifier NULL,
        [Payment_Batch_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Payment_Batch] PRIMARY KEY ([Payment_Batch_ID]),
        CONSTRAINT [FK_Payment_Batch_Payroll_Period_Company_ID_Payroll_Period_ID] FOREIGN KEY ([Company_ID], [Payroll_Period_ID]) REFERENCES [Payroll].[Payroll_Period] ([Company_ID], [Payroll_Period_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE TABLE [Payroll].[Payroll_Line] (
        [Payroll_Line_ID] uniqueidentifier NOT NULL,
        [Payroll_Period_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Payroll_Line_Gross_Amount] decimal(19,4) NOT NULL,
        [Payroll_Line_Deduction_Amount] decimal(19,4) NOT NULL,
        [Payroll_Line_Net_Amount] decimal(19,4) NOT NULL,
        [Payroll_Line_Input_Snapshot] nvarchar(max) NOT NULL,
        [Payroll_Line_Created_At] datetimeoffset NOT NULL,
        [Payroll_Line_Created_By_User_ID] uniqueidentifier NULL,
        [Payroll_Line_Updated_At] datetimeoffset NULL,
        [Payroll_Line_Updated_By_User_ID] uniqueidentifier NULL,
        [Payroll_Line_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Payroll_Line] PRIMARY KEY ([Payroll_Line_ID]),
        CONSTRAINT [AK_Payroll_Line_Company_ID_Payroll_Line_ID] UNIQUE ([Company_ID], [Payroll_Line_ID]),
        CONSTRAINT [FK_Payroll_Line_Payroll_Period_Company_ID_Payroll_Period_ID] FOREIGN KEY ([Company_ID], [Payroll_Period_ID]) REFERENCES [Payroll].[Payroll_Period] ([Company_ID], [Payroll_Period_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE TABLE [Payroll].[Payroll_Adjustment] (
        [Payroll_Adjustment_ID] uniqueidentifier NOT NULL,
        [Payroll_Line_ID] uniqueidentifier NOT NULL,
        [Payroll_Adjustment_Amount] decimal(19,4) NOT NULL,
        [Payroll_Adjustment_Reason] nvarchar(1000) NOT NULL,
        [Payroll_Adjustment_Status] nvarchar(30) NOT NULL,
        [Payroll_Adjustment_Created_At] datetimeoffset NOT NULL,
        [Payroll_Adjustment_Created_By_User_ID] uniqueidentifier NULL,
        [Payroll_Adjustment_Updated_At] datetimeoffset NULL,
        [Payroll_Adjustment_Updated_By_User_ID] uniqueidentifier NULL,
        [Payroll_Adjustment_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Payroll_Adjustment] PRIMARY KEY ([Payroll_Adjustment_ID]),
        CONSTRAINT [FK_Payroll_Adjustment_Payroll_Line_Company_ID_Payroll_Line_ID] FOREIGN KEY ([Company_ID], [Payroll_Line_ID]) REFERENCES [Payroll].[Payroll_Line] ([Company_ID], [Payroll_Line_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payment_Batch_Company_ID_Payment_Batch_Number] ON [Payroll].[Payment_Batch] ([Company_ID], [Payment_Batch_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payment_Batch_Company_ID_Payroll_Period_ID] ON [Payroll].[Payment_Batch] ([Company_ID], [Payroll_Period_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payroll_Adjustment_Company_ID_Payroll_Line_ID] ON [Payroll].[Payroll_Adjustment] ([Company_ID], [Payroll_Line_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payroll_Line_Company_ID_Payroll_Period_ID_Employee_ID] ON [Payroll].[Payroll_Line] ([Company_ID], [Payroll_Period_ID], [Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payroll_Line_Employee_ID] ON [Payroll].[Payroll_Line] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payroll_Period_Attendance_Period_ID] ON [Payroll].[Payroll_Period] ([Attendance_Period_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payroll_Period_Company_ID_Payroll_Period_Code_Payroll_Period_Version_Number] ON [Payroll].[Payroll_Period] ([Company_ID], [Payroll_Period_Code], [Payroll_Period_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payroll_Period_Company_ID_Salary_Policy_ID] ON [Payroll].[Payroll_Period] ([Company_ID], [Salary_Policy_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Salary_Policy_Company_ID_Salary_Policy_Code_Salary_Policy_Version_Number] ON [Payroll].[Salary_Policy] ([Company_ID], [Salary_Policy_Code], [Salary_Policy_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111091406_InitialCreate'
)
BEGIN
    INSERT INTO [Payroll].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111091406_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    ALTER TABLE [Payroll].[Payment_Batch] ADD CONSTRAINT [AK_Payment_Batch_Company_ID_Payment_Batch_ID] UNIQUE ([Company_ID], [Payment_Batch_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE TABLE [Payroll].[Bank_File_Template] (
        [Bank_File_Template_ID] uniqueidentifier NOT NULL,
        [Bank_File_Template_Bank_Code] nvarchar(20) NOT NULL,
        [Bank_File_Template_Name] nvarchar(200) NOT NULL,
        [Bank_File_Template_Format] nvarchar(10) NOT NULL,
        [Bank_File_Template_Columns] nvarchar(4000) NOT NULL,
        [Bank_File_Template_Content_Template] nvarchar(200) NOT NULL,
        [Bank_File_Template_Max_Rows] int NULL,
        [Bank_File_Template_Is_Active] bit NOT NULL,
        [Bank_File_Template_Note] nvarchar(1000) NULL,
        [Bank_File_Template_Created_At] datetimeoffset NOT NULL,
        [Bank_File_Template_Created_By_User_ID] uniqueidentifier NULL,
        [Bank_File_Template_Updated_At] datetimeoffset NULL,
        [Bank_File_Template_Updated_By_User_ID] uniqueidentifier NULL,
        [Bank_File_Template_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Bank_File_Template] PRIMARY KEY ([Bank_File_Template_ID]),
        CONSTRAINT [AK_Bank_File_Template_Company_ID_Bank_File_Template_ID] UNIQUE ([Company_ID], [Bank_File_Template_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE TABLE [Payroll].[Bank_Transfer_Order] (
        [Bank_Transfer_Order_ID] uniqueidentifier NOT NULL,
        [Payment_Batch_ID] uniqueidentifier NOT NULL,
        [Bank_Transfer_Order_Bank_Code] nvarchar(20) NOT NULL,
        [Bank_Transfer_Order_Connector] nvarchar(30) NOT NULL,
        [Bank_Transfer_Order_Provider] nvarchar(100) NULL,
        [Bank_Transfer_Order_Client_Reference] nvarchar(50) NOT NULL,
        [Bank_Transfer_Order_Status] nvarchar(30) NOT NULL,
        [Bank_Transfer_Order_Line_Count] int NOT NULL,
        [Bank_Transfer_Order_Total_Amount] decimal(19,4) NOT NULL,
        [Bank_Transfer_Order_Bank_Reference] nvarchar(100) NULL,
        [Bank_Transfer_Order_Message] nvarchar(1000) NULL,
        [Bank_Transfer_Order_Sent_At] datetimeoffset NULL,
        [Bank_Transfer_Order_Checked_At] datetimeoffset NULL,
        [Bank_Transfer_Order_Completed_At] datetimeoffset NULL,
        [Bank_Transfer_Order_Created_At] datetimeoffset NOT NULL,
        [Bank_Transfer_Order_Created_By_User_ID] uniqueidentifier NULL,
        [Bank_Transfer_Order_Updated_At] datetimeoffset NULL,
        [Bank_Transfer_Order_Updated_By_User_ID] uniqueidentifier NULL,
        [Bank_Transfer_Order_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Bank_Transfer_Order] PRIMARY KEY ([Bank_Transfer_Order_ID]),
        CONSTRAINT [AK_Bank_Transfer_Order_Company_ID_Bank_Transfer_Order_ID] UNIQUE ([Company_ID], [Bank_Transfer_Order_ID]),
        CONSTRAINT [FK_Bank_Transfer_Order_Payment_Batch_Company_ID_Payment_Batch_ID] FOREIGN KEY ([Company_ID], [Payment_Batch_ID]) REFERENCES [Payroll].[Payment_Batch] ([Company_ID], [Payment_Batch_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE TABLE [Payroll].[Payment_Batch_File] (
        [Payment_Batch_File_ID] uniqueidentifier NOT NULL,
        [Payment_Batch_ID] uniqueidentifier NOT NULL,
        [Bank_File_Template_ID] uniqueidentifier NOT NULL,
        [Payment_Batch_File_Part] int NOT NULL,
        [Payment_Batch_File_Name] nvarchar(200) NOT NULL,
        [Payment_Batch_File_Storage_Key] nvarchar(400) NOT NULL,
        [Payment_Batch_File_Sha256] nvarchar(64) NOT NULL,
        [Payment_Batch_File_Row_Count] int NOT NULL,
        [Payment_Batch_File_Total_Amount] decimal(19,4) NOT NULL,
        [Payment_Batch_File_Created_At] datetimeoffset NOT NULL,
        [Payment_Batch_File_Created_By_User_ID] uniqueidentifier NULL,
        [Payment_Batch_File_Updated_At] datetimeoffset NULL,
        [Payment_Batch_File_Updated_By_User_ID] uniqueidentifier NULL,
        [Payment_Batch_File_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Payment_Batch_File] PRIMARY KEY ([Payment_Batch_File_ID]),
        CONSTRAINT [FK_Payment_Batch_File_Bank_File_Template_Company_ID_Bank_File_Template_ID] FOREIGN KEY ([Company_ID], [Bank_File_Template_ID]) REFERENCES [Payroll].[Bank_File_Template] ([Company_ID], [Bank_File_Template_ID]),
        CONSTRAINT [FK_Payment_Batch_File_Payment_Batch_Company_ID_Payment_Batch_ID] FOREIGN KEY ([Company_ID], [Payment_Batch_ID]) REFERENCES [Payroll].[Payment_Batch] ([Company_ID], [Payment_Batch_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE TABLE [Payroll].[Bank_Transfer_Line] (
        [Bank_Transfer_Line_ID] uniqueidentifier NOT NULL,
        [Bank_Transfer_Order_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Bank_Transfer_Line_Account_Number] nvarchar(30) NOT NULL,
        [Bank_Transfer_Line_Holder_Name] nvarchar(200) NOT NULL,
        [Bank_Transfer_Line_Amount] decimal(19,4) NOT NULL,
        [Bank_Transfer_Line_Content] nvarchar(200) NOT NULL,
        [Bank_Transfer_Line_Status] nvarchar(30) NOT NULL,
        [Bank_Transfer_Line_Bank_Reference] nvarchar(100) NULL,
        [Bank_Transfer_Line_Failure_Reason] nvarchar(500) NULL,
        [Bank_Transfer_Line_Created_At] datetimeoffset NOT NULL,
        [Bank_Transfer_Line_Created_By_User_ID] uniqueidentifier NULL,
        [Bank_Transfer_Line_Updated_At] datetimeoffset NULL,
        [Bank_Transfer_Line_Updated_By_User_ID] uniqueidentifier NULL,
        [Bank_Transfer_Line_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Bank_Transfer_Line] PRIMARY KEY ([Bank_Transfer_Line_ID]),
        CONSTRAINT [FK_Bank_Transfer_Line_Bank_Transfer_Order_Company_ID_Bank_Transfer_Order_ID] FOREIGN KEY ([Company_ID], [Bank_Transfer_Order_ID]) REFERENCES [Payroll].[Bank_Transfer_Order] ([Company_ID], [Bank_Transfer_Order_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE INDEX [IX_Bank_Transfer_Line_Bank_Transfer_Order_ID_Bank_Transfer_Line_Status] ON [Payroll].[Bank_Transfer_Line] ([Bank_Transfer_Order_ID], [Bank_Transfer_Line_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE INDEX [IX_Bank_Transfer_Line_Company_ID_Bank_Transfer_Order_ID] ON [Payroll].[Bank_Transfer_Line] ([Company_ID], [Bank_Transfer_Order_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE INDEX [IX_Bank_Transfer_Line_Employee_ID] ON [Payroll].[Bank_Transfer_Line] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Bank_Transfer_Order_Bank_Transfer_Order_Client_Reference] ON [Payroll].[Bank_Transfer_Order] ([Bank_Transfer_Order_Client_Reference]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE INDEX [IX_Bank_Transfer_Order_Bank_Transfer_Order_Status_Company_ID] ON [Payroll].[Bank_Transfer_Order] ([Bank_Transfer_Order_Status], [Company_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE INDEX [IX_Bank_Transfer_Order_Company_ID_Payment_Batch_ID_Bank_Transfer_Order_Bank_Code_Bank_Transfer_Order_Status] ON [Payroll].[Bank_Transfer_Order] ([Company_ID], [Payment_Batch_ID], [Bank_Transfer_Order_Bank_Code], [Bank_Transfer_Order_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE INDEX [IX_Payment_Batch_File_Company_ID_Bank_File_Template_ID] ON [Payroll].[Payment_Batch_File] ([Company_ID], [Bank_File_Template_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    CREATE INDEX [IX_Payment_Batch_File_Company_ID_Payment_Batch_ID] ON [Payroll].[Payment_Batch_File] ([Company_ID], [Payment_Batch_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206073120_BankPayments'
)
BEGIN
    INSERT INTO [Payroll].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206073120_BankPayments', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055153_PaymentBatchLines'
)
BEGIN
    CREATE TABLE [Payroll].[Payment_Batch_Line] (
        [Payment_Batch_Line_ID] uniqueidentifier NOT NULL,
        [Payment_Batch_ID] uniqueidentifier NOT NULL,
        [Payroll_Line_ID] uniqueidentifier NOT NULL,
        [Employee_ID] uniqueidentifier NOT NULL,
        [Payment_Batch_Line_Amount] decimal(19,4) NOT NULL,
        [Payment_Batch_Line_Status] nvarchar(30) NOT NULL,
        [Payment_Batch_Line_Created_At] datetimeoffset NOT NULL,
        [Payment_Batch_Line_Created_By_User_ID] uniqueidentifier NULL,
        [Payment_Batch_Line_Updated_At] datetimeoffset NULL,
        [Payment_Batch_Line_Updated_By_User_ID] uniqueidentifier NULL,
        [Payment_Batch_Line_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Payment_Batch_Line] PRIMARY KEY ([Payment_Batch_Line_ID]),
        CONSTRAINT [FK_Payment_Batch_Line_Payment_Batch_Company_ID_Payment_Batch_ID] FOREIGN KEY ([Company_ID], [Payment_Batch_ID]) REFERENCES [Payroll].[Payment_Batch] ([Company_ID], [Payment_Batch_ID]),
        CONSTRAINT [FK_Payment_Batch_Line_Payroll_Line_Company_ID_Payroll_Line_ID] FOREIGN KEY ([Company_ID], [Payroll_Line_ID]) REFERENCES [Payroll].[Payroll_Line] ([Company_ID], [Payroll_Line_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055153_PaymentBatchLines'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payment_Batch_Line_Company_ID_Payment_Batch_ID_Payroll_Line_ID] ON [Payroll].[Payment_Batch_Line] ([Company_ID], [Payment_Batch_ID], [Payroll_Line_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055153_PaymentBatchLines'
)
BEGIN
    CREATE INDEX [IX_Payment_Batch_Line_Company_ID_Payroll_Line_ID_Payment_Batch_Line_Status] ON [Payroll].[Payment_Batch_Line] ([Company_ID], [Payroll_Line_ID], [Payment_Batch_Line_Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055153_PaymentBatchLines'
)
BEGIN
    CREATE INDEX [IX_Payment_Batch_Line_Employee_ID] ON [Payroll].[Payment_Batch_Line] ([Employee_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055153_PaymentBatchLines'
)
BEGIN
    INSERT INTO [Payroll].[Payment_Batch_Line] ([Payment_Batch_Line_ID], [Payment_Batch_ID], [Payroll_Line_ID], [Employee_ID],
        [Payment_Batch_Line_Amount], [Payment_Batch_Line_Status], [Payment_Batch_Line_Created_At], [Company_ID])
    SELECT NEWID(), b.[Payment_Batch_ID], l.[Payroll_Line_ID], l.[Employee_ID], l.[Payroll_Line_Net_Amount],
        CASE b.[Payment_Batch_Status] WHEN N'Paid' THEN N'Paid' ELSE N'Pending' END, SYSDATETIMEOFFSET(), b.[Company_ID]
    FROM [Payroll].[Payment_Batch] b
    JOIN [Payroll].[Payroll_Line] l ON l.[Company_ID] = b.[Company_ID] AND l.[Payroll_Period_ID] = b.[Payroll_Period_ID]
    WHERE b.[Payment_Batch_Status] IN (N'Requested', N'Paid') AND l.[Payroll_Line_Net_Amount] > 0
        AND NOT EXISTS (SELECT 1 FROM [Payroll].[Payment_Batch_Line] x
                        WHERE x.[Company_ID] = b.[Company_ID] AND x.[Payment_Batch_ID] = b.[Payment_Batch_ID] AND x.[Payroll_Line_ID] = l.[Payroll_Line_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Payroll].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261212055153_PaymentBatchLines'
)
BEGIN
    INSERT INTO [Payroll].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261212055153_PaymentBatchLines', N'10.0.15');
END;

COMMIT;
GO

