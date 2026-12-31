using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediatorSite.Migrations
{
    /// <inheritdoc />
    public partial class UniqueBookingDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Older duplicates would block the unique index and stop the site from starting.
            // Keep every request: the later ones get a fraction of a second, which nobody sees.
            migrationBuilder.Sql("""
                UPDATE Bookings
                SET BookingDate = substr(BookingDate, 1, 19) || '.' || printf('%07d', BookingId)
                WHERE EXISTS (
                    SELECT 1 FROM Bookings AS earlier
                    WHERE earlier.BookingDate = Bookings.BookingDate
                      AND earlier.BookingId < Bookings.BookingId);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_BookingDate",
                table: "Bookings",
                column: "BookingDate",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Bookings_BookingDate",
                table: "Bookings");
        }
    }
}
