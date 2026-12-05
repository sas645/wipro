using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CourierTrack.Infrastructure.Data.Migrations
{
    /// <summary>Deploys the hand-written SQL Server objects: view, stored procedure, scalar function and trigger.</summary>
    public partial class SqlObjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Data.SqlObjects.FailedDeliveryView);
            migrationBuilder.Sql(Data.SqlObjects.TimelineProcedure);
            migrationBuilder.Sql(Data.SqlObjects.ChargeableWeightFunction);
            migrationBuilder.Sql(Data.SqlObjects.StatusAuditTrigger);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Data.SqlObjects.DropAll);
        }
    }
}
