-- Data anomaly audit: one row per check, with a count.
-- Read-only, a single SELECT. Run it before and after a cleanup, or on a schedule, and compare counts.
-- Title matching joins on precomputed keys (no all-pairs comparisons), so it stays cheap on a small database.
--
-- Keys
--   k        title in lowercase, letters and digits only
--   k40      first 40 characters of k; NULL when k is shorter than 8, to avoid matching on tiny titles
--   surname  "Last, First" -> last; "First Last" -> last; only the first listed author counts
-- Title-based counts are candidates for review, not confirmed errors.

WITH book AS MATERIALIZED (
    SELECT b."Id" AS id,
           lower(trim(m."Title")) AS t,
           regexp_replace(lower(m."Title"), '[^a-z0-9]+', '', 'g') AS k,
           m."Title" AS title,
           b."Author" AS author,
           b."GoodreadsBookId" IS NOT NULL AS from_goodreads,
           b."EnrichedAt" AS enriched_at,
           b."LastEnrichmentAttemptAt" AS attempted_at,
           substring(split_part(regexp_replace(lower(trim(b."Author")), '( and |&|;).*$', ''), ',', 1)
                     from '([^[:space:]]+)[[:space:]]*$') AS surname
    FROM "Books" b JOIN "MediaItems" m ON m."Id" = b."Id"
),
book_hl AS MATERIALIZED (
    SELECT "BookId" AS id, count(*) AS n, bool_or("SourceType" = 'clippings') AS clippings
    FROM "Highlights" WHERE "BookId" IS NOT NULL GROUP BY "BookId"
),
article AS MATERIALIZED (
    SELECT DISTINCT left(k, 40) AS k40
    FROM (SELECT regexp_replace(lower(m."Title"), '[^a-z0-9]+', '', 'g') AS k
          FROM "Articles" a JOIN "MediaItems" m ON m."Id" = a."Id") x
    WHERE length(k) >= 8
),
-- Books not in Goodreads that hold highlights: the only ones the highlights sync can have created.
stub AS MATERIALIZED (
    SELECT b.*, h.n, h.clippings, a.k40 IS NOT NULL AS has_article,
           (b.title LIKE '%\_%\_%'
            OR b.author ~* '^(https?://)?([a-z0-9-]+\.)+(com|org|net|io|ca|at|uk|xyz|dev|space)(/|$)') AS looks_like_web_page
    FROM book b
    JOIN book_hl h ON h.id = b.id
    LEFT JOIN article a ON length(b.k) >= 8 AND a.k40 = left(b.k, 40)
    WHERE NOT b.from_goodreads
),
same_title AS MATERIALIZED (
    SELECT k, count(*) AS copies FROM book WHERE k <> '' GROUP BY k HAVING count(*) > 1
),
same_title_author AS MATERIALIZED (
    SELECT b.k, b.surname, count(*) AS copies, count(h.id) AS copies_with_highlights
    FROM book b LEFT JOIN book_hl h ON h.id = b.id
    WHERE b.k <> '' AND b.surname IS NOT NULL
    GROUP BY b.k, b.surname HAVING count(*) > 1
),
-- "X" next to "X: subtitle" or "X (series)", same surname.
subtitle_pair AS MATERIALIZED (
    SELECT DISTINCT s.id AS short_id, l.id AS long_id
    FROM (SELECT id, surname, t, regexp_replace(t, ': .*$', '') AS base FROM book
          UNION ALL
          SELECT id, surname, t, regexp_replace(t, ' \(.*$', '') FROM book) l
    JOIN book s ON s.t = l.base AND s.surname = l.surname AND s.id <> l.id
    WHERE l.base <> l.t
),
topic AS MATERIALIZED (
    SELECT "Id" AS id, "Name" AS name,
           regexp_replace(lower(trim("Name")), '[^a-z0-9]+', '', 'g') AS k
    FROM "Topics"
),
topic_dup AS MATERIALIZED (
    SELECT k, count(*) AS n FROM topic WHERE k <> '' GROUP BY k HAVING count(*) > 1
)
SELECT * FROM (VALUES
    ('A1.1', 'Stub books that match an article title',               (SELECT count(*) FROM stub WHERE has_article)),
    ('A1.2', '  of those, fed by My Clippings',                      (SELECT count(*) FROM stub WHERE has_article AND clippings)),
    ('A1.3', '  highlights held by A1.1 books',                      (SELECT coalesce(sum(n), 0)::bigint FROM stub WHERE has_article)),
    ('A1.4', 'Stub books that look like web pages, no article match', (SELECT count(*) FROM stub WHERE looks_like_web_page AND NOT has_article)),
    ('A2.1', 'Titles held by 2+ books (any author)',                 (SELECT count(*) FROM same_title)),
    ('A2.2', 'Same title and surname, groups',                       (SELECT count(*) FROM same_title_author)),
    ('A2.3', '  extra copies in those groups',                       (SELECT coalesce(sum(copies - 1), 0)::bigint FROM same_title_author)),
    ('A2.4', '  groups with highlights split across copies',         (SELECT count(*) FROM same_title_author WHERE copies_with_highlights > 1)),
    ('A2.5', 'Title vs title + subtitle or series, same surname, pairs', (SELECT count(*) FROM subtitle_pair)),
    ('A3.1', 'Books looked up but not found',                        (SELECT count(*) FROM book WHERE enriched_at IS NULL AND attempted_at IS NOT NULL)),
    ('A3.2', '  of those, not in Goodreads',                         (SELECT count(*) FROM book WHERE enriched_at IS NULL AND attempted_at IS NOT NULL AND NOT from_goodreads)),
    ('A3.3', 'Books never looked up',                                (SELECT count(*) FROM book WHERE enriched_at IS NULL AND attempted_at IS NULL)),
    ('A4.1', 'Highlights with no book or article',                   (SELECT count(*) FROM "Highlights" WHERE "BookId" IS NULL AND "ArticleId" IS NULL)),
    ('A4.2', '  sources those come from',                            (SELECT count(DISTINCT (coalesce("Title", ''), coalesce("Author", ''))) FROM "Highlights" WHERE "BookId" IS NULL AND "ArticleId" IS NULL)),
    ('A5.1', 'Podcast series not enriched',                          (SELECT count(*) FROM "PodcastSeries" WHERE "EnrichedAt" IS NULL)),
    ('A6.1', 'Near-duplicate topic groups',                          (SELECT count(*) FROM topic_dup)),
    ('A6.2', '  topics in those groups',                             (SELECT coalesce(sum(n), 0)::bigint FROM topic_dup)),
    ('A6.3', 'Topics ending in a comma',                             (SELECT count(*) FROM topic WHERE name LIKE '%,')),
    ('A6.4', '  media item links to those topics',                   (SELECT count(*) FROM "MediaItemTopics" l JOIN topic t ON t.id = l."TopicId" WHERE t.name LIKE '%,')),
    ('A7.1', 'Movies sharing a title and year, groups',              (SELECT count(*) FROM (SELECT 1 FROM "Movies" x JOIN "MediaItems" m ON m."Id" = x."Id" GROUP BY lower(trim(m."Title")), x."ReleaseYear" HAVING count(*) > 1) g)),
    ('A7.2', 'TV shows sharing a title and year, groups',            (SELECT count(*) FROM (SELECT 1 FROM "TvShows" x JOIN "MediaItems" m ON m."Id" = x."Id" GROUP BY lower(trim(m."Title")), x."FirstAirYear" HAVING count(*) > 1) g)),
    ('A7.3', 'Movies or TV shows with no TMDB id',                   (SELECT count(*) FROM "Movies" WHERE "TmdbId" IS NULL) + (SELECT count(*) FROM "TvShows" WHERE "TmdbId" IS NULL)),
    ('A7.4', 'Articles sharing a link, groups',                      (SELECT count(*) FROM (SELECT 1 FROM "Articles" x JOIN "MediaItems" m ON m."Id" = x."Id" WHERE m."Link" <> '' GROUP BY lower(regexp_replace(m."Link", '^https?://(www\.)?|/$', '', 'g')) HAVING count(*) > 1) g)),
    -- "Waiting" uses the app's own rule: blank notes and hand-written descriptions are left out.
    ('A8.1', 'Notes waiting for an AI description',                  (SELECT count(*) FROM "Notes" WHERE "AiDescription" IS NULL AND NOT "IsDescriptionManual" AND btrim(coalesce("Content", ''), E' \t\n\r') <> '')),
    ('A8.2', 'Notes with no text',                                   (SELECT count(*) FROM "Notes" WHERE btrim(coalesce("Content", ''), E' \t\n\r') = ''))
) AS audit(code, check_name, n)
ORDER BY code;
