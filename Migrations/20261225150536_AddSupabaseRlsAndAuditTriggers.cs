using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyLog.Migrations
{
    /// <inheritdoc />
    public partial class AddSupabaseRlsAndAuditTriggers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Enable Row-Level Security (RLS) on all public tables so Supabase's Data API
            //    (anon / authenticated keys) cannot read or modify CyLog data directly.
            //    ASP.NET Core connects via EF Core as the database owner role and continues normally.
            migrationBuilder.Sql("""
                ALTER TABLE public.users ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.incidents ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.incident_history ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.incident_notes ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.notifications ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.incident_checklist ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.checklist_templates ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.response_targets ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public.phishing_analyses ENABLE ROW LEVEL SECURITY;
                ALTER TABLE public."__EFMigrationsHistory" ENABLE ROW LEVEL SECURITY;

                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
                        REVOKE ALL ON TABLE
                            public.users,
                            public.incidents,
                            public.incident_history,
                            public.incident_notes,
                            public.notifications,
                            public.incident_checklist,
                            public.checklist_templates,
                            public.response_targets,
                            public.phishing_analyses,
                            public."__EFMigrationsHistory"
                        FROM anon;
                    END IF;

                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
                        REVOKE ALL ON TABLE
                            public.users,
                            public.incidents,
                            public.incident_history,
                            public.incident_notes,
                            public.notifications,
                            public.incident_checklist,
                            public.checklist_templates,
                            public.response_targets,
                            public.phishing_analyses,
                            public."__EFMigrationsHistory"
                        FROM authenticated;
                    END IF;
                END
                $$;
                """);

            // 2. Enforce append-only immutability on audit tables at the database layer
            //    (FR-007 incident_history and FR-016 incident_notes).
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION public.prevent_audit_log_mutation()
                RETURNS trigger
                LANGUAGE plpgsql
                SECURITY INVOKER
                SET search_path = ''
                AS $$
                BEGIN
                    RAISE EXCEPTION 'Rows in %.% are append-only and cannot be %d.',
                        TG_TABLE_SCHEMA, TG_TABLE_NAME, LOWER(TG_OP);
                END;
                $$;

                CREATE TRIGGER trg_incident_history_immutable
                    BEFORE UPDATE OR DELETE ON public.incident_history
                    FOR EACH ROW
                    EXECUTE FUNCTION public.prevent_audit_log_mutation();

                CREATE TRIGGER trg_incident_notes_immutable
                    BEFORE UPDATE OR DELETE ON public.incident_notes
                    FOR EACH ROW
                    EXECUTE FUNCTION public.prevent_audit_log_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_incident_history_immutable ON public.incident_history;
                DROP TRIGGER IF EXISTS trg_incident_notes_immutable ON public.incident_notes;
                DROP FUNCTION IF EXISTS public.prevent_audit_log_mutation();

                ALTER TABLE public.users DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.incidents DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.incident_history DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.incident_notes DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.notifications DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.incident_checklist DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.checklist_templates DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.response_targets DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public.phishing_analyses DISABLE ROW LEVEL SECURITY;
                ALTER TABLE public."__EFMigrationsHistory" DISABLE ROW LEVEL SECURITY;
                """);
        }
    }
}
