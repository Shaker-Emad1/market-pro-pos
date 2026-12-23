using Microsoft.EntityFrameworkCore;

namespace MarketPro.Infrastructure.Persistence;

/// <summary>
/// The API has always created its schema with EnsureCreated, which never alters an
/// existing database. This patcher brings an already-live database up to the
/// current model by adding the tables and columns introduced after the first
/// release. Every statement is guarded, so it is safe to run on every start.
/// </summary>
public static class SchemaPatcher
{
    public static async Task ApplyAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlRawAsync(PostgresSql, ct);
            return;
        }

#if DEBUG
        // SQL Server is the local-development provider only; the deployed host is PostgreSQL.
        if (!db.Database.IsSqlServer()) return;

        var SqlServerSql = @"
IF COL_LENGTH('Sales','DueAmount') IS NULL
    ALTER TABLE Sales ADD DueAmount decimal(18,2) NOT NULL DEFAULT 0;
IF COL_LENGTH('Sales','ReturnedAmount') IS NULL
    ALTER TABLE Sales ADD ReturnedAmount decimal(18,2) NOT NULL DEFAULT 0;
IF COL_LENGTH('Sales','IsCancelled') IS NULL
    ALTER TABLE Sales ADD IsCancelled bit NOT NULL DEFAULT 0;
IF COL_LENGTH('Sales','CancelledAt') IS NULL
    ALTER TABLE Sales ADD CancelledAt datetime2 NULL;
IF COL_LENGTH('Sales','ClientRequestId') IS NULL
    ALTER TABLE Sales ADD ClientRequestId nvarchar(64) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_Sales_ClientRequestId' AND object_id=OBJECT_ID('Sales'))
    CREATE UNIQUE INDEX IX_Sales_ClientRequestId ON Sales(ClientRequestId) WHERE ClientRequestId IS NOT NULL;

IF OBJECT_ID('SalePayments','U') IS NULL
CREATE TABLE SalePayments (
    Id uniqueidentifier NOT NULL PRIMARY KEY,
    SaleId uniqueidentifier NOT NULL,
    Method int NOT NULL,
    Amount decimal(18,2) NOT NULL,
    CreatedAt datetime2 NOT NULL,
    UpdatedAt datetime2 NULL,
    IsDeleted bit NOT NULL DEFAULT 0,
    CONSTRAINT FK_SalePayments_Sales FOREIGN KEY (SaleId) REFERENCES Sales(Id) ON DELETE CASCADE
);

IF OBJECT_ID('SaleReturns','U') IS NULL
CREATE TABLE SaleReturns (
    Id uniqueidentifier NOT NULL PRIMARY KEY,
    SaleId uniqueidentifier NOT NULL,
    ReturnNumber nvarchar(40) NOT NULL,
    ReturnedAt datetime2 NOT NULL,
    RefundAmount decimal(18,2) NOT NULL,
    Reason nvarchar(max) NULL,
    UserId uniqueidentifier NOT NULL,
    IsFullCancel bit NOT NULL DEFAULT 0,
    CreatedAt datetime2 NOT NULL,
    UpdatedAt datetime2 NULL,
    IsDeleted bit NOT NULL DEFAULT 0,
    CONSTRAINT FK_SaleReturns_Sales FOREIGN KEY (SaleId) REFERENCES Sales(Id) ON DELETE CASCADE
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_SaleReturns_ReturnNumber' AND object_id=OBJECT_ID('SaleReturns'))
    CREATE UNIQUE INDEX IX_SaleReturns_ReturnNumber ON SaleReturns(ReturnNumber);

IF OBJECT_ID('SaleReturnItems','U') IS NULL
CREATE TABLE SaleReturnItems (
    Id uniqueidentifier NOT NULL PRIMARY KEY,
    SaleReturnId uniqueidentifier NOT NULL,
    SaleItemId uniqueidentifier NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    ProductNameSnapshot nvarchar(200) NOT NULL,
    Quantity decimal(18,3) NOT NULL,
    UnitPrice decimal(18,2) NOT NULL,
    RefundAmount decimal(18,2) NOT NULL,
    CreatedAt datetime2 NOT NULL,
    UpdatedAt datetime2 NULL,
    IsDeleted bit NOT NULL DEFAULT 0,
    CONSTRAINT FK_SaleReturnItems_SaleReturns FOREIGN KEY (SaleReturnId) REFERENCES SaleReturns(Id) ON DELETE CASCADE,
    CONSTRAINT FK_SaleReturnItems_SaleItems FOREIGN KEY (SaleItemId) REFERENCES SaleItems(Id)
);

IF OBJECT_ID('Suppliers','U') IS NULL
CREATE TABLE Suppliers (
    Id uniqueidentifier NOT NULL PRIMARY KEY,
    Name nvarchar(200) NOT NULL,
    Phone nvarchar(32) NULL,
    Email nvarchar(160) NULL,
    Notes nvarchar(max) NULL,
    Balance decimal(18,2) NOT NULL,
    CreatedAt datetime2 NOT NULL,
    UpdatedAt datetime2 NULL,
    IsDeleted bit NOT NULL DEFAULT 0
);

IF OBJECT_ID('PurchaseInvoices','U') IS NULL
CREATE TABLE PurchaseInvoices (
    Id uniqueidentifier NOT NULL PRIMARY KEY,
    InvoiceNumber nvarchar(40) NOT NULL,
    SupplierId uniqueidentifier NOT NULL,
    InvoiceDate datetime2 NOT NULL,
    SupplierReference nvarchar(64) NULL,
    Notes nvarchar(max) NULL,
    SubTotal decimal(18,2) NOT NULL,
    DiscountAmount decimal(18,2) NOT NULL,
    Total decimal(18,2) NOT NULL,
    PaidAmount decimal(18,2) NOT NULL,
    RemainingAmount decimal(18,2) NOT NULL,
    UserId uniqueidentifier NOT NULL,
    CreatedAt datetime2 NOT NULL,
    UpdatedAt datetime2 NULL,
    IsDeleted bit NOT NULL DEFAULT 0,
    CONSTRAINT FK_PurchaseInvoices_Suppliers FOREIGN KEY (SupplierId) REFERENCES Suppliers(Id)
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_PurchaseInvoices_InvoiceNumber' AND object_id=OBJECT_ID('PurchaseInvoices'))
    CREATE UNIQUE INDEX IX_PurchaseInvoices_InvoiceNumber ON PurchaseInvoices(InvoiceNumber);

IF OBJECT_ID('PurchaseItems','U') IS NULL
CREATE TABLE PurchaseItems (
    Id uniqueidentifier NOT NULL PRIMARY KEY,
    PurchaseInvoiceId uniqueidentifier NOT NULL,
    ProductId uniqueidentifier NOT NULL,
    ProductNameSnapshot nvarchar(200) NOT NULL,
    Quantity decimal(18,3) NOT NULL,
    UnitCost decimal(18,2) NOT NULL,
    LineTotal decimal(18,2) NOT NULL,
    CreatedAt datetime2 NOT NULL,
    UpdatedAt datetime2 NULL,
    IsDeleted bit NOT NULL DEFAULT 0,
    CONSTRAINT FK_PurchaseItems_PurchaseInvoices FOREIGN KEY (PurchaseInvoiceId) REFERENCES PurchaseInvoices(Id) ON DELETE CASCADE,
    CONSTRAINT FK_PurchaseItems_Products FOREIGN KEY (ProductId) REFERENCES Products(Id)
);

IF OBJECT_ID('Shifts','U') IS NULL
CREATE TABLE Shifts (
    Id uniqueidentifier NOT NULL PRIMARY KEY,
    OpenedAt datetime2 NOT NULL,
    ClosedAt datetime2 NULL,
    Status int NOT NULL,
    OpeningCash decimal(18,2) NOT NULL,
    ExpectedCash decimal(18,2) NOT NULL,
    CountedCash decimal(18,2) NOT NULL,
    Variance decimal(18,2) NOT NULL,
    OpenedByUserId uniqueidentifier NOT NULL,
    ClosedByUserId uniqueidentifier NULL,
    Notes nvarchar(max) NULL,
    CreatedAt datetime2 NOT NULL,
    UpdatedAt datetime2 NULL,
    IsDeleted bit NOT NULL DEFAULT 0
);

IF OBJECT_ID('CashExpenses','U') IS NULL
CREATE TABLE CashExpenses (
    Id uniqueidentifier NOT NULL PRIMARY KEY,
    ShiftId uniqueidentifier NOT NULL,
    Amount decimal(18,2) NOT NULL,
    Reason nvarchar(200) NOT NULL,
    UserId uniqueidentifier NOT NULL,
    CreatedAt datetime2 NOT NULL,
    UpdatedAt datetime2 NULL,
    IsDeleted bit NOT NULL DEFAULT 0,
    CONSTRAINT FK_CashExpenses_Shifts FOREIGN KEY (ShiftId) REFERENCES Shifts(Id) ON DELETE CASCADE
);

IF COL_LENGTH('Products','ImageUrl') IS NULL
    ALTER TABLE Products ADD ImageUrl nvarchar(max) NULL;
";

        await db.Database.ExecuteSqlRawAsync(SqlServerSql, ct);
#endif
    }

    private const string PostgresSql = @"
ALTER TABLE ""Sales"" ADD COLUMN IF NOT EXISTS ""DueAmount"" numeric(18,2) NOT NULL DEFAULT 0;
ALTER TABLE ""Sales"" ADD COLUMN IF NOT EXISTS ""ReturnedAmount"" numeric(18,2) NOT NULL DEFAULT 0;
ALTER TABLE ""Sales"" ADD COLUMN IF NOT EXISTS ""IsCancelled"" boolean NOT NULL DEFAULT false;
ALTER TABLE ""Sales"" ADD COLUMN IF NOT EXISTS ""CancelledAt"" timestamp with time zone NULL;
ALTER TABLE ""Sales"" ADD COLUMN IF NOT EXISTS ""ClientRequestId"" character varying(64) NULL;
ALTER TABLE ""Products"" ADD COLUMN IF NOT EXISTS ""ImageUrl"" text NULL;

CREATE UNIQUE INDEX IF NOT EXISTS ""IX_Sales_ClientRequestId"" ON ""Sales"" (""ClientRequestId"") WHERE ""ClientRequestId"" IS NOT NULL;

CREATE TABLE IF NOT EXISTS ""SalePayments"" (
    ""Id"" uuid NOT NULL PRIMARY KEY,
    ""SaleId"" uuid NOT NULL REFERENCES ""Sales""(""Id"") ON DELETE CASCADE,
    ""Method"" integer NOT NULL,
    ""Amount"" numeric(18,2) NOT NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""IsDeleted"" boolean NOT NULL DEFAULT false
);

CREATE TABLE IF NOT EXISTS ""SaleReturns"" (
    ""Id"" uuid NOT NULL PRIMARY KEY,
    ""SaleId"" uuid NOT NULL REFERENCES ""Sales""(""Id"") ON DELETE CASCADE,
    ""ReturnNumber"" character varying(40) NOT NULL,
    ""ReturnedAt"" timestamp with time zone NOT NULL,
    ""RefundAmount"" numeric(18,2) NOT NULL,
    ""Reason"" text NULL,
    ""UserId"" uuid NOT NULL,
    ""IsFullCancel"" boolean NOT NULL DEFAULT false,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""IsDeleted"" boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_SaleReturns_ReturnNumber"" ON ""SaleReturns"" (""ReturnNumber"");

CREATE TABLE IF NOT EXISTS ""SaleReturnItems"" (
    ""Id"" uuid NOT NULL PRIMARY KEY,
    ""SaleReturnId"" uuid NOT NULL REFERENCES ""SaleReturns""(""Id"") ON DELETE CASCADE,
    ""SaleItemId"" uuid NOT NULL REFERENCES ""SaleItems""(""Id""),
    ""ProductId"" uuid NOT NULL,
    ""ProductNameSnapshot"" character varying(200) NOT NULL,
    ""Quantity"" numeric(18,3) NOT NULL,
    ""UnitPrice"" numeric(18,2) NOT NULL,
    ""RefundAmount"" numeric(18,2) NOT NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""IsDeleted"" boolean NOT NULL DEFAULT false
);

CREATE TABLE IF NOT EXISTS ""Suppliers"" (
    ""Id"" uuid NOT NULL PRIMARY KEY,
    ""Name"" character varying(200) NOT NULL,
    ""Phone"" character varying(32) NULL,
    ""Email"" character varying(160) NULL,
    ""Notes"" text NULL,
    ""Balance"" numeric(18,2) NOT NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""IsDeleted"" boolean NOT NULL DEFAULT false
);

CREATE TABLE IF NOT EXISTS ""PurchaseInvoices"" (
    ""Id"" uuid NOT NULL PRIMARY KEY,
    ""InvoiceNumber"" character varying(40) NOT NULL,
    ""SupplierId"" uuid NOT NULL REFERENCES ""Suppliers""(""Id""),
    ""InvoiceDate"" timestamp with time zone NOT NULL,
    ""SupplierReference"" character varying(64) NULL,
    ""Notes"" text NULL,
    ""SubTotal"" numeric(18,2) NOT NULL,
    ""DiscountAmount"" numeric(18,2) NOT NULL,
    ""Total"" numeric(18,2) NOT NULL,
    ""PaidAmount"" numeric(18,2) NOT NULL,
    ""RemainingAmount"" numeric(18,2) NOT NULL,
    ""UserId"" uuid NOT NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""IsDeleted"" boolean NOT NULL DEFAULT false
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_PurchaseInvoices_InvoiceNumber"" ON ""PurchaseInvoices"" (""InvoiceNumber"");

CREATE TABLE IF NOT EXISTS ""PurchaseItems"" (
    ""Id"" uuid NOT NULL PRIMARY KEY,
    ""PurchaseInvoiceId"" uuid NOT NULL REFERENCES ""PurchaseInvoices""(""Id"") ON DELETE CASCADE,
    ""ProductId"" uuid NOT NULL REFERENCES ""Products""(""Id""),
    ""ProductNameSnapshot"" character varying(200) NOT NULL,
    ""Quantity"" numeric(18,3) NOT NULL,
    ""UnitCost"" numeric(18,2) NOT NULL,
    ""LineTotal"" numeric(18,2) NOT NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""IsDeleted"" boolean NOT NULL DEFAULT false
);

CREATE TABLE IF NOT EXISTS ""Shifts"" (
    ""Id"" uuid NOT NULL PRIMARY KEY,
    ""OpenedAt"" timestamp with time zone NOT NULL,
    ""ClosedAt"" timestamp with time zone NULL,
    ""Status"" integer NOT NULL,
    ""OpeningCash"" numeric(18,2) NOT NULL,
    ""ExpectedCash"" numeric(18,2) NOT NULL,
    ""CountedCash"" numeric(18,2) NOT NULL,
    ""Variance"" numeric(18,2) NOT NULL,
    ""OpenedByUserId"" uuid NOT NULL,
    ""ClosedByUserId"" uuid NULL,
    ""Notes"" text NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""IsDeleted"" boolean NOT NULL DEFAULT false
);

CREATE TABLE IF NOT EXISTS ""CashExpenses"" (
    ""Id"" uuid NOT NULL PRIMARY KEY,
    ""ShiftId"" uuid NOT NULL REFERENCES ""Shifts""(""Id"") ON DELETE CASCADE,
    ""Amount"" numeric(18,2) NOT NULL,
    ""Reason"" character varying(200) NOT NULL,
    ""UserId"" uuid NOT NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL,
    ""UpdatedAt"" timestamp with time zone NULL,
    ""IsDeleted"" boolean NOT NULL DEFAULT false
);
";
}
