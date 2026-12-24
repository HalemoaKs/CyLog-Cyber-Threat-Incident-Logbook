using CyLog.Models;

namespace CyLog.Data
{
    // Static seed data shared by AppDbContext.OnModelCreating (HasData),
    // ensuring both cylog.db and in-memory EnsureCreated() test databases start populated.
    public static class ChecklistAndTargetSeeder
    {
        public static ChecklistTemplate[] GetChecklistTemplates()
        {
            return new[]
            {
                // Phishing (6 steps)
                new ChecklistTemplate { TemplateId = 1, IncidentType = "Phishing", StepOrder = 1, StepText = "Confirm the sender, headers, and suspicious links or attachments." },
                new ChecklistTemplate { TemplateId = 2, IncidentType = "Phishing", StepOrder = 2, StepText = "Do not click links or open attachments; isolate any affected device if interacted with." },
                new ChecklistTemplate { TemplateId = 3, IncidentType = "Phishing", StepOrder = 3, StepText = "Block the sender address, domain, or malicious URLs in email and web filters." },
                new ChecklistTemplate { TemplateId = 4, IncidentType = "Phishing", StepOrder = 4, StepText = "Search mail logs to identify other recipients and remove matching messages." },
                new ChecklistTemplate { TemplateId = 5, IncidentType = "Phishing", StepOrder = 5, StepText = "Reset credentials and review sign-in activity for any user who clicked or replied." },
                new ChecklistTemplate { TemplateId = 6, IncidentType = "Phishing", StepOrder = 6, StepText = "Advise affected users and document findings in the incident record." },

                // Malware (6 steps)
                new ChecklistTemplate { TemplateId = 7, IncidentType = "Malware", StepOrder = 1, StepText = "Disconnect the affected device from the network to stop lateral spread." },
                new ChecklistTemplate { TemplateId = 8, IncidentType = "Malware", StepOrder = 2, StepText = "Identify the malware type, file path, and detection alert details." },
                new ChecklistTemplate { TemplateId = 9, IncidentType = "Malware", StepOrder = 3, StepText = "Run a full antivirus/EDR scan and quarantine or remove detected threats." },
                new ChecklistTemplate { TemplateId = 10, IncidentType = "Malware", StepOrder = 4, StepText = "Check connected drives, shared folders, and nearby endpoints for infection." },
                new ChecklistTemplate { TemplateId = 11, IncidentType = "Malware", StepOrder = 5, StepText = "Apply pending operating system and software security patches before reconnecting." },
                new ChecklistTemplate { TemplateId = 12, IncidentType = "Malware", StepOrder = 6, StepText = "Monitor the device for reinfection and document root cause and remediation." },

                // Unauthorized Access (6 steps)
                new ChecklistTemplate { TemplateId = 13, IncidentType = "Unauthorized Access", StepOrder = 1, StepText = "Identify the compromised account, system, or resource accessed without permission." },
                new ChecklistTemplate { TemplateId = 14, IncidentType = "Unauthorized Access", StepOrder = 2, StepText = "Terminate active unauthorized sessions and block suspicious IP addresses." },
                new ChecklistTemplate { TemplateId = 15, IncidentType = "Unauthorized Access", StepOrder = 3, StepText = "Reset passwords, rotate API keys or tokens, and enforce multi-factor authentication." },
                new ChecklistTemplate { TemplateId = 16, IncidentType = "Unauthorized Access", StepOrder = 4, StepText = "Review audit logs to determine the timeline, scope, and accessed data." },
                new ChecklistTemplate { TemplateId = 17, IncidentType = "Unauthorized Access", StepOrder = 5, StepText = "Verify permissions and remove unauthorized accounts or privilege changes." },
                new ChecklistTemplate { TemplateId = 18, IncidentType = "Unauthorized Access", StepOrder = 6, StepText = "Confirm system integrity and document findings for escalation if needed." },

                // Data Loss or Leak (6 steps)
                new ChecklistTemplate { TemplateId = 19, IncidentType = "Data Loss or Leak", StepOrder = 1, StepText = "Identify what data was exposed or lost and classify its sensitivity." },
                new ChecklistTemplate { TemplateId = 20, IncidentType = "Data Loss or Leak", StepOrder = 2, StepText = "Contain the exposure by revoking public links, shares, or external access." },
                new ChecklistTemplate { TemplateId = 21, IncidentType = "Data Loss or Leak", StepOrder = 3, StepText = "Preserve logs, messages, and evidence showing how the leak or loss occurred." },
                new ChecklistTemplate { TemplateId = 22, IncidentType = "Data Loss or Leak", StepOrder = 4, StepText = "Determine affected individuals, systems, and potential legal or policy impacts." },
                new ChecklistTemplate { TemplateId = 23, IncidentType = "Data Loss or Leak", StepOrder = 5, StepText = "Notify the Administrator and relevant stakeholders for breach assessment." },
                new ChecklistTemplate { TemplateId = 24, IncidentType = "Data Loss or Leak", StepOrder = 6, StepText = "Restore lost data from verified backups and document preventive controls." },

                // Lost or Stolen Device (6 steps)
                new ChecklistTemplate { TemplateId = 25, IncidentType = "Lost or Stolen Device", StepOrder = 1, StepText = "Record device details including owner, asset tag, serial number, and data stored." },
                new ChecklistTemplate { TemplateId = 26, IncidentType = "Lost or Stolen Device", StepOrder = 2, StepText = "Trigger remote lock or locate the device via endpoint management if available." },
                new ChecklistTemplate { TemplateId = 27, IncidentType = "Lost or Stolen Device", StepOrder = 3, StepText = "Revoke device access tokens, VPN certificates, email sync, and active sessions." },
                new ChecklistTemplate { TemplateId = 28, IncidentType = "Lost or Stolen Device", StepOrder = 4, StepText = "Reset passwords for accounts used on the device and enable MFA where missing." },
                new ChecklistTemplate { TemplateId = 29, IncidentType = "Lost or Stolen Device", StepOrder = 5, StepText = "Execute remote wipe if recovery is unlikely or sensitive data is at risk." },
                new ChecklistTemplate { TemplateId = 30, IncidentType = "Lost or Stolen Device", StepOrder = 6, StepText = "File a lost/stolen asset report and document encryption status and outcome." },

                // Password Compromise (6 steps)
                new ChecklistTemplate { TemplateId = 31, IncidentType = "Password Compromise", StepOrder = 1, StepText = "Force an immediate password reset on the compromised account." },
                new ChecklistTemplate { TemplateId = 32, IncidentType = "Password Compromise", StepOrder = 2, StepText = "Revoke all active sessions, refresh tokens, and remembered devices." },
                new ChecklistTemplate { TemplateId = 33, IncidentType = "Password Compromise", StepOrder = 3, StepText = "Enable or reset multi-factor authentication and verify recovery methods." },
                new ChecklistTemplate { TemplateId = 34, IncidentType = "Password Compromise", StepOrder = 4, StepText = "Review recent login logs and account activity for unauthorized changes." },
                new ChecklistTemplate { TemplateId = 35, IncidentType = "Password Compromise", StepOrder = 5, StepText = "Check for suspicious email forwarding rules, delegates, or app integrations." },
                new ChecklistTemplate { TemplateId = 36, IncidentType = "Password Compromise", StepOrder = 6, StepText = "Remind the user about unique passwords and confirm normal access is restored." },

                // Other (6 steps)
                new ChecklistTemplate { TemplateId = 37, IncidentType = "Other", StepOrder = 1, StepText = "Gather initial facts, affected users, devices, and incident timeline." },
                new ChecklistTemplate { TemplateId = 38, IncidentType = "Other", StepOrder = 2, StepText = "Assess immediate risk and take temporary containment steps if needed." },
                new ChecklistTemplate { TemplateId = 39, IncidentType = "Other", StepOrder = 3, StepText = "Verify whether the event relates to another security category or duplicate report." },
                new ChecklistTemplate { TemplateId = 40, IncidentType = "Other", StepOrder = 4, StepText = "Collect supporting logs, screenshots, or system evidence." },
                new ChecklistTemplate { TemplateId = 41, IncidentType = "Other", StepOrder = 5, StepText = "Implement corrective actions or escalate to the appropriate specialist team." },
                new ChecklistTemplate { TemplateId = 42, IncidentType = "Other", StepOrder = 6, StepText = "Confirm normal operations are restored and document lessons learned." }
            };
        }

        public static ResponseTarget[] GetDefaultResponseTargets()
        {
            // BR-12 defaults
            return new[]
            {
                new ResponseTarget { Severity = "Critical", HoursToStart = 1 },
                new ResponseTarget { Severity = "High", HoursToStart = 4 },
                new ResponseTarget { Severity = "Medium", HoursToStart = 24 },
                new ResponseTarget { Severity = "Low", HoursToStart = 72 }
            };
        }
    }
}
