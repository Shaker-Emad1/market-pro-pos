using MarketPro.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MarketPro.Application.Common.Interfaces;

public interface IAppDbContext
{
    DbSet<Product> Products { get; }
    DbSet<Category> Categories { get; }
    DbSet<Customer> Customers { get; }
    DbSet<Sale> Sales { get; }
    DbSet<SaleItem> SaleItems { get; }
    DbSet<SalePayment> SalePayments { get; }
    DbSet<SaleReturn> SaleReturns { get; }
    DbSet<SaleReturnItem> SaleReturnItems { get; }
    DbSet<Supplier> Suppliers { get; }
    DbSet<PurchaseInvoice> PurchaseInvoices { get; }
    DbSet<PurchaseItem> PurchaseItems { get; }
    DbSet<Shift> Shifts { get; }
    DbSet<CashExpense> CashExpenses { get; }
    DbSet<InventoryMovement> InventoryMovements { get; }
    DbSet<User> Users { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Stop tracking an entity, so a failed save can be retried cleanly.</summary>
    void Detach<TEntity>(TEntity entity) where TEntity : class;
}
