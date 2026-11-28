# 0018 — Attachment files live behind a store interface, found by our own keys

**Context.** A trip's attachments are photos and PDFs. They need a place that is not the database rows: about 60 photos a day of a few hundred kilobytes would grow PostgreSQL by gigabytes a year, and the May infrastructure estimate already puts the files on Supabase Storage. The provider may change (Supabase, another S3-compatible service, a disk during development), and nothing in the repository stores files yet. Michele, 2026-11-28: the store must be interchangeable, without vendor-specific libraries where possible.

**Decision.** Operations writes, reads and deletes files through one interface of its own, with three operations: put a stream under a key, open a stream from a key, delete a key. The key is made by the backend from the trip and the attachment (`trips/{tripId}/{attachmentId}`), never chosen by the store; content type, size, document and authorship live in the `trip_attachments` row in PostgreSQL. The implementation is chosen by configuration. The first one keeps files in a local folder. An S3-compatible one speaks HTTP with SigV4 signing directly, with no vendor SDK.

**Why.** Keys owned by the backend make the files of one store copyable to another without touching the rows. The rows hold everything the application reads, so a store only stores. The domain and the endpoints see the interface alone, so their tests do not depend on the provider.

**Consequences.** Removing an attachment is a logical removal of the row; the file stays (RNF-10). Moving to production means writing the S3-compatible implementation (backlog). The backend streams files to the back office; there are no URLs signed by the store.

**Considered options.** Files as `bytea` in PostgreSQL (simplest, one backup, but the database grows with every photo); the vendor's SDK (Supabase or AWS), which ties the code to one provider.
