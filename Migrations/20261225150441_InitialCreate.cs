using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CyLog.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "checklist_templates",
                columns: table => new
                {
                    template_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    incident_type = table.Column<string>(type: "text", nullable: false),
                    step_order = table.Column<int>(type: "integer", nullable: false),
                    step_text = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checklist_templates", x => x.template_id);
                });

            migrationBuilder.CreateTable(
                name: "response_targets",
                columns: table => new
                {
                    severity = table.Column<string>(type: "text", nullable: false),
                    hours_to_start = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_response_targets", x => x.severity);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    failed_login_attempts = table.Column<int>(type: "integer", nullable: false),
                    first_failed_login_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    lockout_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    full_name = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.user_id);
                });

            migrationBuilder.CreateTable(
                name: "incidents",
                columns: table => new
                {
                    incident_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    incident_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    severity = table.Column<string>(type: "text", nullable: false),
                    reported_by = table.Column<int>(type: "integer", nullable: false),
                    assigned_to = table.Column<int>(type: "integer", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    resolution_outcome = table.Column<string>(type: "text", nullable: true),
                    resolution_summary = table.Column<string>(type: "text", nullable: true),
                    action_taken = table.Column<string>(type: "text", nullable: true),
                    root_cause = table.Column<string>(type: "text", nullable: true),
                    escalated_to = table.Column<string>(type: "text", nullable: true),
                    duplicate_of = table.Column<int>(type: "integer", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    email_text = table.Column<string>(type: "text", nullable: true),
                    phishing_label = table.Column<string>(type: "text", nullable: true),
                    phishing_review = table.Column<string>(type: "text", nullable: true),
                    reporter_feedback = table.Column<string>(type: "text", nullable: true),
                    closed_by = table.Column<int>(type: "integer", nullable: true),
                    closure_note = table.Column<string>(type: "text", nullable: true),
                    respond_by = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incidents", x => x.incident_id);
                    table.ForeignKey(
                        name: "FK_incidents_incidents_duplicate_of",
                        column: x => x.duplicate_of,
                        principalTable: "incidents",
                        principalColumn: "incident_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_incidents_users_assigned_to",
                        column: x => x.assigned_to,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_incidents_users_closed_by",
                        column: x => x.closed_by,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_incidents_users_reported_by",
                        column: x => x.reported_by,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "incident_checklist",
                columns: table => new
                {
                    item_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    incident_id = table.Column<int>(type: "integer", nullable: false),
                    step_text = table.Column<string>(type: "text", nullable: false),
                    is_done = table.Column<bool>(type: "boolean", nullable: false),
                    done_by = table.Column<int>(type: "integer", nullable: true),
                    done_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incident_checklist", x => x.item_id);
                    table.ForeignKey(
                        name: "FK_incident_checklist_incidents_incident_id",
                        column: x => x.incident_id,
                        principalTable: "incidents",
                        principalColumn: "incident_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_incident_checklist_users_done_by",
                        column: x => x.done_by,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "incident_history",
                columns: table => new
                {
                    history_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    incident_id = table.Column<int>(type: "integer", nullable: false),
                    changed_by = table.Column<int>(type: "integer", nullable: true),
                    field_changed = table.Column<string>(type: "text", nullable: false),
                    old_value = table.Column<string>(type: "text", nullable: true),
                    new_value = table.Column<string>(type: "text", nullable: true),
                    changed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incident_history", x => x.history_id);
                    table.ForeignKey(
                        name: "FK_incident_history_incidents_incident_id",
                        column: x => x.incident_id,
                        principalTable: "incidents",
                        principalColumn: "incident_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_incident_history_users_changed_by",
                        column: x => x.changed_by,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "incident_notes",
                columns: table => new
                {
                    note_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    incident_id = table.Column<int>(type: "integer", nullable: false),
                    author_id = table.Column<int>(type: "integer", nullable: false),
                    note_text = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incident_notes", x => x.note_id);
                    table.ForeignKey(
                        name: "FK_incident_notes_incidents_incident_id",
                        column: x => x.incident_id,
                        principalTable: "incidents",
                        principalColumn: "incident_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_incident_notes_users_author_id",
                        column: x => x.author_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notifications",
                columns: table => new
                {
                    notification_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    incident_id = table.Column<int>(type: "integer", nullable: false),
                    message = table.Column<string>(type: "text", nullable: false),
                    is_read = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notifications", x => x.notification_id);
                    table.ForeignKey(
                        name: "FK_notifications_incidents_incident_id",
                        column: x => x.incident_id,
                        principalTable: "incidents",
                        principalColumn: "incident_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_notifications_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "phishing_analyses",
                columns: table => new
                {
                    analysis_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    analyzed_by = table.Column<int>(type: "integer", nullable: false),
                    email_excerpt = table.Column<string>(type: "text", nullable: false),
                    risk_level = table.Column<string>(type: "text", nullable: false),
                    indicators = table.Column<string>(type: "text", nullable: false),
                    incident_id = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_phishing_analyses", x => x.analysis_id);
                    table.ForeignKey(
                        name: "FK_phishing_analyses_incidents_incident_id",
                        column: x => x.incident_id,
                        principalTable: "incidents",
                        principalColumn: "incident_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_phishing_analyses_users_analyzed_by",
                        column: x => x.analyzed_by,
                        principalTable: "users",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "checklist_templates",
                columns: new[] { "template_id", "incident_type", "step_order", "step_text" },
                values: new object[,]
                {
                    { 1, "Phishing", 1, "Confirm the sender, headers, and suspicious links or attachments." },
                    { 2, "Phishing", 2, "Do not click links or open attachments; isolate any affected device if interacted with." },
                    { 3, "Phishing", 3, "Block the sender address, domain, or malicious URLs in email and web filters." },
                    { 4, "Phishing", 4, "Search mail logs to identify other recipients and remove matching messages." },
                    { 5, "Phishing", 5, "Reset credentials and review sign-in activity for any user who clicked or replied." },
                    { 6, "Phishing", 6, "Advise affected users and document findings in the incident record." },
                    { 7, "Malware", 1, "Disconnect the affected device from the network to stop lateral spread." },
                    { 8, "Malware", 2, "Identify the malware type, file path, and detection alert details." },
                    { 9, "Malware", 3, "Run a full antivirus/EDR scan and quarantine or remove detected threats." },
                    { 10, "Malware", 4, "Check connected drives, shared folders, and nearby endpoints for infection." },
                    { 11, "Malware", 5, "Apply pending operating system and software security patches before reconnecting." },
                    { 12, "Malware", 6, "Monitor the device for reinfection and document root cause and remediation." },
                    { 13, "Unauthorized Access", 1, "Identify the compromised account, system, or resource accessed without permission." },
                    { 14, "Unauthorized Access", 2, "Terminate active unauthorized sessions and block suspicious IP addresses." },
                    { 15, "Unauthorized Access", 3, "Reset passwords, rotate API keys or tokens, and enforce multi-factor authentication." },
                    { 16, "Unauthorized Access", 4, "Review audit logs to determine the timeline, scope, and accessed data." },
                    { 17, "Unauthorized Access", 5, "Verify permissions and remove unauthorized accounts or privilege changes." },
                    { 18, "Unauthorized Access", 6, "Confirm system integrity and document findings for escalation if needed." },
                    { 19, "Data Loss or Leak", 1, "Identify what data was exposed or lost and classify its sensitivity." },
                    { 20, "Data Loss or Leak", 2, "Contain the exposure by revoking public links, shares, or external access." },
                    { 21, "Data Loss or Leak", 3, "Preserve logs, messages, and evidence showing how the leak or loss occurred." },
                    { 22, "Data Loss or Leak", 4, "Determine affected individuals, systems, and potential legal or policy impacts." },
                    { 23, "Data Loss or Leak", 5, "Notify the Administrator and relevant stakeholders for breach assessment." },
                    { 24, "Data Loss or Leak", 6, "Restore lost data from verified backups and document preventive controls." },
                    { 25, "Lost or Stolen Device", 1, "Record device details including owner, asset tag, serial number, and data stored." },
                    { 26, "Lost or Stolen Device", 2, "Trigger remote lock or locate the device via endpoint management if available." },
                    { 27, "Lost or Stolen Device", 3, "Revoke device access tokens, VPN certificates, email sync, and active sessions." },
                    { 28, "Lost or Stolen Device", 4, "Reset passwords for accounts used on the device and enable MFA where missing." },
                    { 29, "Lost or Stolen Device", 5, "Execute remote wipe if recovery is unlikely or sensitive data is at risk." },
                    { 30, "Lost or Stolen Device", 6, "File a lost/stolen asset report and document encryption status and outcome." },
                    { 31, "Password Compromise", 1, "Force an immediate password reset on the compromised account." },
                    { 32, "Password Compromise", 2, "Revoke all active sessions, refresh tokens, and remembered devices." },
                    { 33, "Password Compromise", 3, "Enable or reset multi-factor authentication and verify recovery methods." },
                    { 34, "Password Compromise", 4, "Review recent login logs and account activity for unauthorized changes." },
                    { 35, "Password Compromise", 5, "Check for suspicious email forwarding rules, delegates, or app integrations." },
                    { 36, "Password Compromise", 6, "Remind the user about unique passwords and confirm normal access is restored." },
                    { 37, "Other", 1, "Gather initial facts, affected users, devices, and incident timeline." },
                    { 38, "Other", 2, "Assess immediate risk and take temporary containment steps if needed." },
                    { 39, "Other", 3, "Verify whether the event relates to another security category or duplicate report." },
                    { 40, "Other", 4, "Collect supporting logs, screenshots, or system evidence." },
                    { 41, "Other", 5, "Implement corrective actions or escalate to the appropriate specialist team." },
                    { 42, "Other", 6, "Confirm normal operations are restored and document lessons learned." }
                });

            migrationBuilder.InsertData(
                table: "response_targets",
                columns: new[] { "severity", "hours_to_start" },
                values: new object[,]
                {
                    { "Critical", 1 },
                    { "High", 4 },
                    { "Low", 72 },
                    { "Medium", 24 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_checklist_templates_incident_type_step_order",
                table: "checklist_templates",
                columns: new[] { "incident_type", "step_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_incident_checklist_done_by",
                table: "incident_checklist",
                column: "done_by");

            migrationBuilder.CreateIndex(
                name: "IX_incident_checklist_incident_id",
                table: "incident_checklist",
                column: "incident_id");

            migrationBuilder.CreateIndex(
                name: "IX_incident_history_changed_by",
                table: "incident_history",
                column: "changed_by");

            migrationBuilder.CreateIndex(
                name: "IX_incident_history_incident_id_changed_at",
                table: "incident_history",
                columns: new[] { "incident_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "IX_incident_notes_author_id",
                table: "incident_notes",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "IX_incident_notes_incident_id_created_at",
                table: "incident_notes",
                columns: new[] { "incident_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_incidents_assigned_to",
                table: "incidents",
                column: "assigned_to");

            migrationBuilder.CreateIndex(
                name: "IX_incidents_closed_by",
                table: "incidents",
                column: "closed_by");

            migrationBuilder.CreateIndex(
                name: "IX_incidents_duplicate_of",
                table: "incidents",
                column: "duplicate_of");

            migrationBuilder.CreateIndex(
                name: "IX_incidents_incident_date",
                table: "incidents",
                column: "incident_date");

            migrationBuilder.CreateIndex(
                name: "IX_incidents_reported_by",
                table: "incidents",
                column: "reported_by");

            migrationBuilder.CreateIndex(
                name: "IX_incidents_status_severity",
                table: "incidents",
                columns: new[] { "status", "severity" });

            migrationBuilder.CreateIndex(
                name: "IX_notifications_incident_id",
                table: "notifications",
                column: "incident_id");

            migrationBuilder.CreateIndex(
                name: "IX_notifications_user_id_is_read_created_at",
                table: "notifications",
                columns: new[] { "user_id", "is_read", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_phishing_analyses_analyzed_by",
                table: "phishing_analyses",
                column: "analyzed_by");

            migrationBuilder.CreateIndex(
                name: "IX_phishing_analyses_created_at",
                table: "phishing_analyses",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_phishing_analyses_incident_id",
                table: "phishing_analyses",
                column: "incident_id");

            migrationBuilder.CreateIndex(
                name: "IX_users_email",
                table: "users",
                column: "email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "checklist_templates");

            migrationBuilder.DropTable(
                name: "incident_checklist");

            migrationBuilder.DropTable(
                name: "incident_history");

            migrationBuilder.DropTable(
                name: "incident_notes");

            migrationBuilder.DropTable(
                name: "notifications");

            migrationBuilder.DropTable(
                name: "phishing_analyses");

            migrationBuilder.DropTable(
                name: "response_targets");

            migrationBuilder.DropTable(
                name: "incidents");

            migrationBuilder.DropTable(
                name: "users");
        }
    }
}
