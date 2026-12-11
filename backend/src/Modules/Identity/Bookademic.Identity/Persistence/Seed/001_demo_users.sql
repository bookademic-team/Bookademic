-- M1 Identity – synthetic demo users, one or more per role (US-02). Owner: Mehmet.
-- Runs only when Database:ApplySeedData is true (Development, docker compose); never in tests.
-- Synthetic data only (KVKK): invented names; every address starts with "demo." so it cannot be a real person's. Password for every account: Demo1234!
-- (PasswordHasher v3 hash below; the plain password is listed in the root README, demo users).
-- Fixed ids so other modules' seed files can refer to these users.

INSERT INTO identity.users (id, email, full_name, password_hash, role) VALUES
    ('00000000-0000-0000-0000-000000000101', 'demo.student1@ankarabilim.edu.tr',   'Deniz Demo',     'AQAAAAIAAYagAAAAEN8hSaVPjJEC48Ud9x1odvogjxHBzQIuZXiChV9hUBD7ESEehv3I5IWc67QObkh27g==', 'STUDENT'),
    ('00000000-0000-0000-0000-000000000102', 'demo.student2@ankarabilim.edu.tr',   'Ece Örnek',      'AQAAAAIAAYagAAAAEN8hSaVPjJEC48Ud9x1odvogjxHBzQIuZXiChV9hUBD7ESEehv3I5IWc67QObkh27g==', 'STUDENT'),
    ('00000000-0000-0000-0000-000000000201', 'demo.instructor1@ankarabilim.edu.tr','Kaan Hoca',      'AQAAAAIAAYagAAAAEN8hSaVPjJEC48Ud9x1odvogjxHBzQIuZXiChV9hUBD7ESEehv3I5IWc67QObkh27g==', 'INSTRUCTOR'),
    ('00000000-0000-0000-0000-000000000301', 'demo.assistant1@ankarabilim.edu.tr', 'Selin Asistan',  'AQAAAAIAAYagAAAAEN8hSaVPjJEC48Ud9x1odvogjxHBzQIuZXiChV9hUBD7ESEehv3I5IWc67QObkh27g==', 'RESEARCH_ASSISTANT'),
    ('00000000-0000-0000-0000-000000000401', 'demo.secretary1@ankarabilim.edu.tr', 'Mert Sekreter',  'AQAAAAIAAYagAAAAEN8hSaVPjJEC48Ud9x1odvogjxHBzQIuZXiChV9hUBD7ESEehv3I5IWc67QObkh27g==', 'SECRETARY'),
    ('00000000-0000-0000-0000-000000000501', 'demo.admin@ankarabilim.edu.tr',      'Admin Demo',     'AQAAAAIAAYagAAAAEN8hSaVPjJEC48Ud9x1odvogjxHBzQIuZXiChV9hUBD7ESEehv3I5IWc67QObkh27g==', 'ADMIN')
ON CONFLICT (id) DO NOTHING;
