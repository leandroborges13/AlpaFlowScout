using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Scout.Infrastructure.Dados.Migracoes
{
    /// <inheritdoc />
    public partial class ListaCurta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "alvos_lista_curta",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    usuario_id = table.Column<int>(type: "integer", nullable: false),
                    atleta_id = table.Column<int>(type: "integer", nullable: false),
                    posicao = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ordem = table.Column<int>(type: "integer", nullable: false),
                    anotacao = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    criado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    atualizado_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alvos_lista_curta", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_alvos_lista_curta_usuario_id_atleta_id",
                table: "alvos_lista_curta",
                columns: new[] { "usuario_id", "atleta_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alvos_lista_curta");
        }
    }
}
