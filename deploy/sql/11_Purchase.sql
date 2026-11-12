IF OBJECT_ID(N'[Purchase].[__EFMigrationsHistory]') IS NULL
BEGIN
    IF SCHEMA_ID(N'Purchase') IS NULL EXEC(N'CREATE SCHEMA [Purchase];');
    CREATE TABLE [Purchase].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134705_InitialCreate'
)
BEGIN
    IF SCHEMA_ID(N'Purchase') IS NULL EXEC(N'CREATE SCHEMA [Purchase];');
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134705_InitialCreate'
)
BEGIN
    CREATE TABLE [Purchase].[Partner] (
        [Partner_ID] uniqueidentifier NOT NULL,
        [Partner_Code] nvarchar(30) NOT NULL,
        [Partner_Name] nvarchar(300) NOT NULL,
        [Partner_Type] nvarchar(30) NOT NULL,
        [Partner_Tax_Number] nvarchar(50) NULL,
        [Partner_Email] nvarchar(320) NULL,
        [Partner_Status] nvarchar(30) NOT NULL,
        [Partner_Created_At] datetimeoffset NOT NULL,
        [Partner_Created_By_User_ID] uniqueidentifier NULL,
        [Partner_Updated_At] datetimeoffset NULL,
        [Partner_Updated_By_User_ID] uniqueidentifier NULL,
        [Partner_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Partner] PRIMARY KEY ([Partner_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134705_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Partner_Company_ID_Partner_Code] ON [Purchase].[Partner] ([Company_ID], [Partner_Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111134705_InitialCreate'
)
BEGIN
    INSERT INTO [Purchase].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111134705_InitialCreate', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    ALTER TABLE [Purchase].[Partner] ADD CONSTRAINT [AK_Partner_Company_ID_Partner_ID] UNIQUE ([Company_ID], [Partner_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE TABLE [Purchase].[Purchase_Request] (
        [Purchase_Request_ID] uniqueidentifier NOT NULL,
        [Department_ID] uniqueidentifier NOT NULL,
        [Project_ID] uniqueidentifier NULL,
        [Purchase_Request_Number] nvarchar(50) NOT NULL,
        [Purchase_Request_Reason] nvarchar(1000) NOT NULL,
        [Purchase_Request_Status] nvarchar(30) NOT NULL,
        [Purchase_Request_Created_At] datetimeoffset NOT NULL,
        [Purchase_Request_Created_By_User_ID] uniqueidentifier NULL,
        [Purchase_Request_Updated_At] datetimeoffset NULL,
        [Purchase_Request_Updated_By_User_ID] uniqueidentifier NULL,
        [Purchase_Request_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Purchase_Request] PRIMARY KEY ([Purchase_Request_ID]),
        CONSTRAINT [AK_Purchase_Request_Company_ID_Purchase_Request_ID] UNIQUE ([Company_ID], [Purchase_Request_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE TABLE [Purchase].[Supplier] (
        [Supplier_ID] uniqueidentifier NOT NULL,
        [Partner_ID] uniqueidentifier NOT NULL,
        [Supplier_Rating] nvarchar(100) NULL,
        [Supplier_Status] nvarchar(30) NOT NULL,
        [Supplier_Created_At] datetimeoffset NOT NULL,
        [Supplier_Created_By_User_ID] uniqueidentifier NULL,
        [Supplier_Updated_At] datetimeoffset NULL,
        [Supplier_Updated_By_User_ID] uniqueidentifier NULL,
        [Supplier_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Supplier] PRIMARY KEY ([Supplier_ID]),
        CONSTRAINT [AK_Supplier_Company_ID_Supplier_ID] UNIQUE ([Company_ID], [Supplier_ID]),
        CONSTRAINT [FK_Supplier_Partner_Company_ID_Partner_ID] FOREIGN KEY ([Company_ID], [Partner_ID]) REFERENCES [Purchase].[Partner] ([Company_ID], [Partner_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE TABLE [Purchase].[Purchase_Request_Line] (
        [Purchase_Request_Line_ID] uniqueidentifier NOT NULL,
        [Purchase_Request_ID] uniqueidentifier NOT NULL,
        [Item_ID] uniqueidentifier NULL,
        [Purchase_Request_Line_Description] nvarchar(500) NOT NULL,
        [Purchase_Request_Line_Quantity] decimal(18,4) NOT NULL,
        [Purchase_Request_Line_Estimated_Amount] decimal(19,4) NOT NULL,
        [Budget_Line_ID] uniqueidentifier NULL,
        [Purchase_Request_Line_Created_At] datetimeoffset NOT NULL,
        [Purchase_Request_Line_Created_By_User_ID] uniqueidentifier NULL,
        [Purchase_Request_Line_Updated_At] datetimeoffset NULL,
        [Purchase_Request_Line_Updated_By_User_ID] uniqueidentifier NULL,
        [Purchase_Request_Line_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Purchase_Request_Line] PRIMARY KEY ([Purchase_Request_Line_ID]),
        CONSTRAINT [FK_Purchase_Request_Line_Purchase_Request_Company_ID_Purchase_Request_ID] FOREIGN KEY ([Company_ID], [Purchase_Request_ID]) REFERENCES [Purchase].[Purchase_Request] ([Company_ID], [Purchase_Request_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE TABLE [Purchase].[Purchase_Order] (
        [Purchase_Order_ID] uniqueidentifier NOT NULL,
        [Supplier_ID] uniqueidentifier NOT NULL,
        [Purchase_Request_ID] uniqueidentifier NULL,
        [Purchase_Order_Number] nvarchar(50) NOT NULL,
        [Purchase_Order_Version_Number] int NOT NULL,
        [Purchase_Order_Currency_Code] char(3) NOT NULL,
        [Contract_Document_ID] uniqueidentifier NULL,
        [Purchase_Order_Status] nvarchar(30) NOT NULL,
        [Purchase_Order_Created_At] datetimeoffset NOT NULL,
        [Purchase_Order_Created_By_User_ID] uniqueidentifier NULL,
        [Purchase_Order_Updated_At] datetimeoffset NULL,
        [Purchase_Order_Updated_By_User_ID] uniqueidentifier NULL,
        [Purchase_Order_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Purchase_Order] PRIMARY KEY ([Purchase_Order_ID]),
        CONSTRAINT [AK_Purchase_Order_Company_ID_Purchase_Order_ID] UNIQUE ([Company_ID], [Purchase_Order_ID]),
        CONSTRAINT [FK_Purchase_Order_Purchase_Request_Company_ID_Purchase_Request_ID] FOREIGN KEY ([Company_ID], [Purchase_Request_ID]) REFERENCES [Purchase].[Purchase_Request] ([Company_ID], [Purchase_Request_ID]),
        CONSTRAINT [FK_Purchase_Order_Supplier_Company_ID_Supplier_ID] FOREIGN KEY ([Company_ID], [Supplier_ID]) REFERENCES [Purchase].[Supplier] ([Company_ID], [Supplier_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE TABLE [Purchase].[Supplier_Quotation] (
        [Supplier_Quotation_ID] uniqueidentifier NOT NULL,
        [Supplier_ID] uniqueidentifier NOT NULL,
        [Purchase_Request_ID] uniqueidentifier NOT NULL,
        [Supplier_Quotation_Amount] decimal(19,4) NOT NULL,
        [Supplier_Quotation_Currency_Code] char(3) NOT NULL,
        [Supplier_Quotation_Valid_To] date NULL,
        [Document_ID] uniqueidentifier NULL,
        [Supplier_Quotation_Status] nvarchar(30) NOT NULL,
        [Supplier_Quotation_Created_At] datetimeoffset NOT NULL,
        [Supplier_Quotation_Created_By_User_ID] uniqueidentifier NULL,
        [Supplier_Quotation_Updated_At] datetimeoffset NULL,
        [Supplier_Quotation_Updated_By_User_ID] uniqueidentifier NULL,
        [Supplier_Quotation_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Supplier_Quotation] PRIMARY KEY ([Supplier_Quotation_ID]),
        CONSTRAINT [FK_Supplier_Quotation_Purchase_Request_Company_ID_Purchase_Request_ID] FOREIGN KEY ([Company_ID], [Purchase_Request_ID]) REFERENCES [Purchase].[Purchase_Request] ([Company_ID], [Purchase_Request_ID]),
        CONSTRAINT [FK_Supplier_Quotation_Supplier_Company_ID_Supplier_ID] FOREIGN KEY ([Company_ID], [Supplier_ID]) REFERENCES [Purchase].[Supplier] ([Company_ID], [Supplier_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE TABLE [Purchase].[Goods_Receipt] (
        [Goods_Receipt_ID] uniqueidentifier NOT NULL,
        [Purchase_Order_ID] uniqueidentifier NOT NULL,
        [Stock_Movement_ID] uniqueidentifier NULL,
        [Goods_Receipt_Received_At] datetimeoffset NOT NULL,
        [Goods_Receipt_Status] nvarchar(30) NOT NULL,
        [Goods_Receipt_Created_At] datetimeoffset NOT NULL,
        [Goods_Receipt_Created_By_User_ID] uniqueidentifier NULL,
        [Goods_Receipt_Updated_At] datetimeoffset NULL,
        [Goods_Receipt_Updated_By_User_ID] uniqueidentifier NULL,
        [Goods_Receipt_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Goods_Receipt] PRIMARY KEY ([Goods_Receipt_ID]),
        CONSTRAINT [AK_Goods_Receipt_Company_ID_Goods_Receipt_ID] UNIQUE ([Company_ID], [Goods_Receipt_ID]),
        CONSTRAINT [FK_Goods_Receipt_Purchase_Order_Company_ID_Purchase_Order_ID] FOREIGN KEY ([Company_ID], [Purchase_Order_ID]) REFERENCES [Purchase].[Purchase_Order] ([Company_ID], [Purchase_Order_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE TABLE [Purchase].[Purchase_Order_Line] (
        [Purchase_Order_Line_ID] uniqueidentifier NOT NULL,
        [Purchase_Order_ID] uniqueidentifier NOT NULL,
        [Item_ID] uniqueidentifier NULL,
        [Purchase_Order_Line_Description] nvarchar(500) NOT NULL,
        [Purchase_Order_Line_Quantity] decimal(18,4) NOT NULL,
        [Purchase_Order_Line_Unit_Price] decimal(19,4) NOT NULL,
        [Budget_Line_ID] uniqueidentifier NULL,
        [Purchase_Order_Line_Created_At] datetimeoffset NOT NULL,
        [Purchase_Order_Line_Created_By_User_ID] uniqueidentifier NULL,
        [Purchase_Order_Line_Updated_At] datetimeoffset NULL,
        [Purchase_Order_Line_Updated_By_User_ID] uniqueidentifier NULL,
        [Purchase_Order_Line_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Purchase_Order_Line] PRIMARY KEY ([Purchase_Order_Line_ID]),
        CONSTRAINT [AK_Purchase_Order_Line_Company_ID_Purchase_Order_Line_ID] UNIQUE ([Company_ID], [Purchase_Order_Line_ID]),
        CONSTRAINT [FK_Purchase_Order_Line_Purchase_Order_Company_ID_Purchase_Order_ID] FOREIGN KEY ([Company_ID], [Purchase_Order_ID]) REFERENCES [Purchase].[Purchase_Order] ([Company_ID], [Purchase_Order_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE TABLE [Purchase].[Supplier_Invoice] (
        [Supplier_Invoice_ID] uniqueidentifier NOT NULL,
        [Supplier_ID] uniqueidentifier NOT NULL,
        [Purchase_Order_ID] uniqueidentifier NULL,
        [Supplier_Invoice_Number] nvarchar(100) NOT NULL,
        [Supplier_Invoice_Issued_Date] date NOT NULL,
        [Supplier_Invoice_Amount] decimal(19,4) NOT NULL,
        [Supplier_Invoice_Currency_Code] char(3) NOT NULL,
        [Supplier_Invoice_Status] nvarchar(30) NOT NULL,
        [Supplier_Invoice_Created_At] datetimeoffset NOT NULL,
        [Supplier_Invoice_Created_By_User_ID] uniqueidentifier NULL,
        [Supplier_Invoice_Updated_At] datetimeoffset NULL,
        [Supplier_Invoice_Updated_By_User_ID] uniqueidentifier NULL,
        [Supplier_Invoice_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Supplier_Invoice] PRIMARY KEY ([Supplier_Invoice_ID]),
        CONSTRAINT [FK_Supplier_Invoice_Purchase_Order_Company_ID_Purchase_Order_ID] FOREIGN KEY ([Company_ID], [Purchase_Order_ID]) REFERENCES [Purchase].[Purchase_Order] ([Company_ID], [Purchase_Order_ID]),
        CONSTRAINT [FK_Supplier_Invoice_Supplier_Company_ID_Supplier_ID] FOREIGN KEY ([Company_ID], [Supplier_ID]) REFERENCES [Purchase].[Supplier] ([Company_ID], [Supplier_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE TABLE [Purchase].[Goods_Receipt_Line] (
        [Goods_Receipt_Line_ID] uniqueidentifier NOT NULL,
        [Goods_Receipt_ID] uniqueidentifier NOT NULL,
        [Purchase_Order_Line_ID] uniqueidentifier NOT NULL,
        [Goods_Receipt_Line_Accepted_Quantity] decimal(18,4) NOT NULL,
        [Goods_Receipt_Line_Rejected_Quantity] decimal(18,4) NOT NULL,
        [Goods_Receipt_Line_Created_At] datetimeoffset NOT NULL,
        [Goods_Receipt_Line_Created_By_User_ID] uniqueidentifier NULL,
        [Goods_Receipt_Line_Updated_At] datetimeoffset NULL,
        [Goods_Receipt_Line_Updated_By_User_ID] uniqueidentifier NULL,
        [Goods_Receipt_Line_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Goods_Receipt_Line] PRIMARY KEY ([Goods_Receipt_Line_ID]),
        CONSTRAINT [FK_Goods_Receipt_Line_Goods_Receipt_Company_ID_Goods_Receipt_ID] FOREIGN KEY ([Company_ID], [Goods_Receipt_ID]) REFERENCES [Purchase].[Goods_Receipt] ([Company_ID], [Goods_Receipt_ID]),
        CONSTRAINT [FK_Goods_Receipt_Line_Purchase_Order_Line_Company_ID_Purchase_Order_Line_ID] FOREIGN KEY ([Company_ID], [Purchase_Order_Line_ID]) REFERENCES [Purchase].[Purchase_Order_Line] ([Company_ID], [Purchase_Order_Line_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE TABLE [Purchase].[Service_Acceptance] (
        [Service_Acceptance_ID] uniqueidentifier NOT NULL,
        [Purchase_Order_Line_ID] uniqueidentifier NOT NULL,
        [Service_Acceptance_Accepted_Amount] decimal(19,4) NOT NULL,
        [Document_ID] uniqueidentifier NOT NULL,
        [Service_Acceptance_Status] nvarchar(30) NOT NULL,
        [Service_Acceptance_Created_At] datetimeoffset NOT NULL,
        [Service_Acceptance_Created_By_User_ID] uniqueidentifier NULL,
        [Service_Acceptance_Updated_At] datetimeoffset NULL,
        [Service_Acceptance_Updated_By_User_ID] uniqueidentifier NULL,
        [Service_Acceptance_Row_Version] rowversion NOT NULL,
        [Company_ID] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_Service_Acceptance] PRIMARY KEY ([Service_Acceptance_ID]),
        CONSTRAINT [FK_Service_Acceptance_Purchase_Order_Line_Company_ID_Purchase_Order_Line_ID] FOREIGN KEY ([Company_ID], [Purchase_Order_Line_ID]) REFERENCES [Purchase].[Purchase_Order_Line] ([Company_ID], [Purchase_Order_Line_ID])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Goods_Receipt_Company_ID_Purchase_Order_ID] ON [Purchase].[Goods_Receipt] ([Company_ID], [Purchase_Order_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Goods_Receipt_Stock_Movement_ID] ON [Purchase].[Goods_Receipt] ([Stock_Movement_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Goods_Receipt_Line_Company_ID_Goods_Receipt_ID] ON [Purchase].[Goods_Receipt_Line] ([Company_ID], [Goods_Receipt_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Goods_Receipt_Line_Company_ID_Purchase_Order_Line_ID] ON [Purchase].[Goods_Receipt_Line] ([Company_ID], [Purchase_Order_Line_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Purchase_Order_Company_ID_Purchase_Order_Number_Purchase_Order_Version_Number] ON [Purchase].[Purchase_Order] ([Company_ID], [Purchase_Order_Number], [Purchase_Order_Version_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Purchase_Order_Company_ID_Purchase_Request_ID] ON [Purchase].[Purchase_Order] ([Company_ID], [Purchase_Request_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Purchase_Order_Company_ID_Supplier_ID] ON [Purchase].[Purchase_Order] ([Company_ID], [Supplier_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Purchase_Order_Contract_Document_ID] ON [Purchase].[Purchase_Order] ([Contract_Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Purchase_Order_Line_Budget_Line_ID] ON [Purchase].[Purchase_Order_Line] ([Budget_Line_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Purchase_Order_Line_Company_ID_Purchase_Order_ID_Purchase_Order_Line_Description] ON [Purchase].[Purchase_Order_Line] ([Company_ID], [Purchase_Order_ID], [Purchase_Order_Line_Description]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Purchase_Order_Line_Item_ID] ON [Purchase].[Purchase_Order_Line] ([Item_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Purchase_Request_Company_ID_Purchase_Request_Number] ON [Purchase].[Purchase_Request] ([Company_ID], [Purchase_Request_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Purchase_Request_Department_ID] ON [Purchase].[Purchase_Request] ([Department_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Purchase_Request_Project_ID] ON [Purchase].[Purchase_Request] ([Project_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Purchase_Request_Line_Budget_Line_ID] ON [Purchase].[Purchase_Request_Line] ([Budget_Line_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Purchase_Request_Line_Company_ID_Purchase_Request_ID] ON [Purchase].[Purchase_Request_Line] ([Company_ID], [Purchase_Request_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Purchase_Request_Line_Item_ID] ON [Purchase].[Purchase_Request_Line] ([Item_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Service_Acceptance_Company_ID_Purchase_Order_Line_ID] ON [Purchase].[Service_Acceptance] ([Company_ID], [Purchase_Order_Line_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Service_Acceptance_Document_ID] ON [Purchase].[Service_Acceptance] ([Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Supplier_Company_ID_Partner_ID] ON [Purchase].[Supplier] ([Company_ID], [Partner_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Supplier_Invoice_Company_ID_Purchase_Order_ID] ON [Purchase].[Supplier_Invoice] ([Company_ID], [Purchase_Order_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Supplier_Invoice_Company_ID_Supplier_ID_Supplier_Invoice_Number] ON [Purchase].[Supplier_Invoice] ([Company_ID], [Supplier_ID], [Supplier_Invoice_Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Supplier_Quotation_Company_ID_Purchase_Request_ID] ON [Purchase].[Supplier_Quotation] ([Company_ID], [Purchase_Request_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Supplier_Quotation_Company_ID_Supplier_ID] ON [Purchase].[Supplier_Quotation] ([Company_ID], [Supplier_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    CREATE INDEX [IX_Supplier_Quotation_Document_ID] ON [Purchase].[Supplier_Quotation] ([Document_ID]);
END;

IF NOT EXISTS (
    SELECT * FROM [Purchase].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261111150409_PurchasingCore'
)
BEGIN
    INSERT INTO [Purchase].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261111150409_PurchasingCore', N'10.0.14');
END;

COMMIT;
GO

