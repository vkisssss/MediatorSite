using System;

using Microsoft.EntityFrameworkCore;

namespace MediatorSite.Models;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Booking> Bookings { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // The database has the last word on double bookings: a check in code alone
        // lets two simultaneous requests take the same slot.
        modelBuilder.Entity<Booking>().HasIndex(b => b.BookingDate).IsUnique();
    }
}