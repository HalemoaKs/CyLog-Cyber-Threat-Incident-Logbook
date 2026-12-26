using System;
using System.Linq;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services
{
    // FR-016: Investigation notes timeline (list notes and add immutable notes).
    public class IncidentNoteService
    {
        private readonly AppDbContext _db;
        private readonly NotificationService _notifications;

        private readonly IncidentHistoryService _history;

        public IncidentNoteService(AppDbContext db, IncidentHistoryService history, NotificationService notifications)
        {
            _db = db;
            _notifications = notifications;
            _history = history;
        }

        // GET /api/incidents/{id}/notes (IT Staff, Administrator)
        public NoteListResponse GetNotes(int incidentId, User? currentUser)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            // FSD Section 7: Only IT Staff and Administrators can view the notes timeline.
            if (currentUser.Role != "IT Staff" && currentUser.Role != "Administrator")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to view this page.");
            }

            bool exists = _db.Incidents.Any(i => i.IncidentId == incidentId);
            if (!exists)
            {
                throw new IncidentLifecycleException(404, "NOT_FOUND", "Incident not found.");
            }

            // Order chronologically so the timeline reads oldest-to-newest.
            var rows = _db.IncidentNotes
                .Where(n => n.IncidentId == incidentId)
                .OrderBy(n => n.CreatedAt)
                .ThenBy(n => n.NoteId)
                .ToList();

            // Load author names in one lookup dictionary.
            var authorNames = _db.Users.ToDictionary(u => u.UserId, u => u.FullName);

            NoteListResponse response = new NoteListResponse();
            foreach (var row in rows)
            {
                string authorName = authorNames.ContainsKey(row.AuthorId) ? authorNames[row.AuthorId] : "Unknown";
                response.Items.Add(new NoteItemDto
                {
                    NoteId = row.NoteId,
                    AuthorId = row.AuthorId,
                    AuthorName = authorName,
                    NoteText = row.NoteText,
                    CreatedAt = IncidentLifecycleService.ToIso(row.CreatedAt)
                });
            }

            return response;
        }

        // POST /api/incidents/{id}/notes (Assigned responder, Administrator)
        public CreateNoteResponse AddNote(int incidentId, CreateNoteRequest? request, User? currentUser)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            Incident? incident = _db.Incidents.FirstOrDefault(i => i.IncidentId == incidentId);
            if (incident == null)
            {
                throw new IncidentLifecycleException(404, "NOT_FOUND", "Incident not found.");
            }

            // FSD Section 4 & 7: Only the assigned responder or an Administrator can add notes.
            if (currentUser.Role != "Administrator" && (currentUser.Role != "IT Staff" || incident.AssignedTo != currentUser.UserId))
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "Only the assigned responder or an Administrator can add notes.");
            }

            // BR-5: Closed incidents are read-only.
            if (incident.Status == "Closed")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "Closed incidents are read-only.");
            }

            string text = (request?.NoteText ?? "").Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Please fill in note_text.", "note_text");
            }

            IncidentNote note = new IncidentNote
            {
                IncidentId = incident.IncidentId,
                AuthorId = currentUser.UserId,
                NoteText = text,
                CreatedAt = DateTime.UtcNow
            };

            _db.IncidentNotes.Add(note);
            _history.RecordHistory(incidentId, currentUser.UserId, "note", null, "Added");
            if (incident.AssignedTo.HasValue && incident.AssignedTo != currentUser.UserId)
                _notifications.NotifyUser(incident.AssignedTo.Value, incidentId, $"A note was added to incident #{incidentId}.");
            else
                _notifications.NotifyAdministrators(incidentId, $"A note was added to incident #{incidentId}.");
            _db.SaveChanges();

            return new CreateNoteResponse
            {
                NoteId = note.NoteId,
                AuthorId = note.AuthorId,
                CreatedAt = IncidentLifecycleService.ToIso(note.CreatedAt)
            };
        }
    }
}
