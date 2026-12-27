import { describe, it, expect } from 'vitest';
import {
  buildVideoPayload, buildEpisodePayload, buildSeriesPayload,
  buildMoviePayload, buildTvShowPayload, buildBookPayload, buildWebsitePayload, supportsSkipEnrichment,
  buildMediaPayload, mapMediaItemToFormValues,
} from './schema';

describe('buildVideoPayload', () => {
  it('does not send the removed channelName field', () => {
    const payload = buildVideoPayload({ title: 'V', platform: 'YouTube', channelName: 'ignored' });
    expect(payload).not.toHaveProperty('channelName');
  });

  it('sends the video fields the backend DTO accepts', () => {
    const payload = buildVideoPayload({
      title: 'V',
      platform: 'Vimeo',
      lengthInSeconds: '120',
      externalId: 'abc123',
    });
    expect(payload).toMatchObject({
      mediaType: 'Video',
      platform: 'Vimeo',
      lengthInSeconds: 120,
      externalId: 'abc123',
    });
  });
});

describe('buildEpisodePayload', () => {
  it('sends seriesId (not parentPodcastId) and the episode fields', () => {
    const payload = buildEpisodePayload({
      title: 'E',
      selectedPodcastSeries: { id: 'series-guid' },
      durationInSeconds: '1800',
      episodeNumber: '12',
      seasonNumber: '2',
      releaseDate: '2021-05-01',
      audioLink: 'https://x.mp3',
    });
    expect(payload).not.toHaveProperty('parentPodcastId');
    expect(payload).toMatchObject({
      seriesId: 'series-guid',
      durationInSeconds: 1800,
      episodeNumber: 12,
      seasonNumber: 2,
      releaseDate: '2021-05-01',
      audioLink: 'https://x.mp3',
    });
  });

  it('falls back to podcastSeriesId when no series object is selected', () => {
    const payload = buildEpisodePayload({ title: 'E', podcastSeriesId: 'fallback-guid' });
    expect(payload.seriesId).toBe('fallback-guid');
  });
});

describe('buildSeriesPayload', () => {
  it('builds a podcast series payload with publisher and no episode-only fields', () => {
    const payload = buildSeriesPayload({ title: 'S', publisher: 'NPR' });
    expect(payload).toMatchObject({ mediaType: 'Podcast', publisher: 'NPR' });
    expect(payload).not.toHaveProperty('seriesId');
  });

  it('sends the feed URL, and null when it is blank', () => {
    expect(buildSeriesPayload({ title: 'S', rssFeedUrl: ' https://example.com/feed.xml ' }).rssFeedUrl)
      .toBe('https://example.com/feed.xml');
    expect(buildSeriesPayload({ title: 'S', rssFeedUrl: '  ' }).rssFeedUrl).toBeNull();
  });
});

describe('buildMoviePayload', () => {
  it('includes the expanded movie fields with numeric coercion', () => {
    const payload = buildMoviePayload({
      title: 'M', director: 'D', cast: 'A, B',
      releaseYear: '1999', runtimeMinutes: '136', mpaaRating: 'R',
      tagline: 'tag', homepage: 'https://x', originalLanguage: 'en', originalTitle: 'OT',
    });
    expect(payload).toMatchObject({
      mediaType: 'Movie', director: 'D', cast: 'A, B',
      releaseYear: 1999, runtimeMinutes: 136, mpaaRating: 'R',
      tagline: 'tag', homepage: 'https://x', originalLanguage: 'en', originalTitle: 'OT',
    });
  });

  it('nulls out blank optional fields', () => {
    const payload = buildMoviePayload({ title: 'M' });
    expect(payload.director).toBeNull();
    expect(payload.releaseYear).toBeNull();
  });
});

describe('buildTvShowPayload', () => {
  it('includes the expanded tv show fields with numeric coercion', () => {
    const payload = buildTvShowPayload({
      title: 'T', creator: 'C', cast: 'A',
      firstAirYear: '2008', lastAirYear: '2013', numberOfSeasons: '5', numberOfEpisodes: '62',
      contentRating: 'TV-14', originalName: 'ON',
    });
    expect(payload).toMatchObject({
      mediaType: 'TVShow', creator: 'C', cast: 'A',
      firstAirYear: 2008, lastAirYear: 2013, numberOfSeasons: 5, numberOfEpisodes: 62,
      contentRating: 'TV-14', originalName: 'ON',
    });
  });
});

describe('buildBookPayload', () => {
  it('includes the newly mapped book fields', () => {
    const payload = buildBookPayload({
      title: 'B', author: 'Au',
      publisher: 'Pub', yearPublished: '2014', dateRead: '2020-01-01', myReview: 'great',
    });
    expect(payload).toMatchObject({
      mediaType: 'Book', author: 'Au',
      publisher: 'Pub', yearPublished: 2014, dateRead: '2020-01-01', myReview: 'great',
    });
  });
});

describe('series and skip-enrichment fields', () => {
  it('sends the series, marks the book as part of a series, and sends the skip flag', () => {
    const payload = buildBookPayload({
      title: 'The Golem\'s Eye', author: 'Jonathan Stroud',
      partOfSeries: false, seriesName: ' Bartimaeus ', seriesPosition: '2', skipEnrichment: true,
    });
    expect(payload).toMatchObject({
      partOfSeries: true, seriesName: 'Bartimaeus', seriesPosition: '2', skipEnrichment: true,
    });
  });

  it('sends blank series fields as empty text so the stored series is cleared', () => {
    const payload = buildBookPayload({ title: 'B', author: 'Au', partOfSeries: false, seriesName: '', seriesPosition: '' });
    expect(payload).toMatchObject({ partOfSeries: false, seriesName: '', seriesPosition: '', skipEnrichment: false });
  });

  it('prefills the series and the skip flag from a stored book', () => {
    const values = mapMediaItemToFormValues({
      mediaType: 'Book', title: 'The Golem\'s Eye', author: 'Jonathan Stroud',
      seriesName: 'Bartimaeus', seriesPosition: '2', skipEnrichment: true,
    });
    expect(values).toMatchObject({ seriesName: 'Bartimaeus', seriesPosition: '2', skipEnrichment: true });
  });

  it('offers the skip checkbox for enriched types only', () => {
    expect(supportsSkipEnrichment('Book')).toBe(true);
    expect(supportsSkipEnrichment('Channel')).toBe(true);
    expect(supportsSkipEnrichment('Podcast', 'Series')).toBe(true);
    expect(supportsSkipEnrichment('Podcast', 'Episode')).toBe(false);
    expect(supportsSkipEnrichment('Article')).toBe(false);
  });
});

describe('mapMediaItemToFormValues', () => {
  it('returns blank defaults for a null item', () => {
    const values = mapMediaItemToFormValues(null);
    expect(values.title).toBe('');
    expect(values.mediaType).toBe('');
  });

  it('maps the common base fields and formats dates as yyyy-MM-dd', () => {
    const values = mapMediaItemToFormValues({
      mediaType: 'Movie',
      title: 'Inception',
      status: 'Completed',
      dateCompleted: '2021-07-04T00:00:00Z',
      rating: 'Like',
      ownershipStatus: 'Streamed',
      topics: ['dreams'],
      genres: ['sci-fi'],
    });
    expect(values).toMatchObject({
      mediaType: 'Movie',
      title: 'Inception',
      status: 'Completed',
      dateCompleted: '2021-07-04',
      rating: 'Like',
      ownershipStatus: 'Streamed',
      topics: ['dreams'],
      genres: ['sci-fi'],
    });
  });

  it('round-trips Book detail fields, coercing numbers to strings', () => {
    const values = mapMediaItemToFormValues({
      mediaType: 'Book',
      title: 'Dune',
      author: 'Herbert',
      publisher: 'Chilton',
      yearPublished: 1965,
      dateRead: '2020-01-02T00:00:00Z',
      myReview: 'classic',
      format: 'Physical',
      partOfSeries: true,
    });
    expect(values).toMatchObject({
      author: 'Herbert',
      publisher: 'Chilton',
      yearPublished: '1965',
      dateRead: '2020-01-02',
      myReview: 'classic',
      format: 'Physical',
      partOfSeries: true,
    });
  });

  it('maps a podcast episode with its parent series selection', () => {
    const values = mapMediaItemToFormValues({
      mediaType: 'Podcast',
      podcastType: 'Episode',
      title: 'Ep 1',
      seriesId: 'series-guid',
      seriesTitle: 'The Series',
      durationInSeconds: 1800,
      episodeNumber: 5,
      releaseDate: '2021-05-01T00:00:00Z',
      audioLink: 'https://x.mp3',
    });
    expect(values).toMatchObject({
      podcastType: 'Episode',
      podcastSeriesId: 'series-guid',
      durationInSeconds: '1800',
      episodeNumber: '5',
      releaseDate: '2021-05-01',
      audioLink: 'https://x.mp3',
    });
    expect(values.selectedPodcastSeries).toMatchObject({ id: 'series-guid', title: 'The Series' });
  });

  it('maps a podcast series with publisher', () => {
    const values = mapMediaItemToFormValues({
      mediaType: 'Podcast',
      podcastType: 'Series',
      title: 'My Show',
      publisher: 'NPR',
    });
    expect(values).toMatchObject({ podcastType: 'Series', publisher: 'NPR' });
  });

  it('maps Video detail fields', () => {
    const values = mapMediaItemToFormValues({
      mediaType: 'Video',
      title: 'Clip',
      platform: 'Vimeo',
      lengthInSeconds: 120,
      externalId: 'abc123',
    });
    expect(values).toMatchObject({ platform: 'Vimeo', lengthInSeconds: '120', externalId: 'abc123' });
  });
});

describe('buildWebsitePayload', () => {
  it('sends the link as url, with the website fields and no ownership status', () => {
    const payload = buildWebsitePayload({
      title: 'Example Blog',
      link: 'https://example.com/blog',
      status: 'Uncharted',
      ownershipStatus: 'Own',
      rssFeedUrl: ' https://example.com/feed.xml ',
      author: 'Ada',
      publication: '',
      topics: ['tech'],
      genres: [],
    });

    expect(payload).toMatchObject({
      url: 'https://example.com/blog',
      title: 'Example Blog',
      status: 'Uncharted',
      rssFeedUrl: 'https://example.com/feed.xml',
      author: 'Ada',
      publication: null,
      topics: ['tech'],
      genres: [],
    });
    expect(payload).not.toHaveProperty('link');
    expect(payload).not.toHaveProperty('ownershipStatus');
  });
});

describe('mapMediaItemToFormValues for a Website', () => {
  it('prefills the RSS feed, author and publication', () => {
    const values = mapMediaItemToFormValues({
      mediaType: 'Website',
      title: 'Example Blog',
      link: 'https://example.com/blog',
      rssFeedUrl: 'https://example.com/feed.xml',
      author: 'Ada',
      publication: 'Example',
    });

    expect(values).toMatchObject({
      mediaType: 'Website',
      link: 'https://example.com/blog',
      rssFeedUrl: 'https://example.com/feed.xml',
      author: 'Ada',
      publication: 'Example',
    });
  });
});

describe('rating and completion date by status', () => {
  const statuses = ['Uncharted', 'ActivelyExploring', 'Completed', 'Abandoned'];

  it.each(statuses)('keeps the rating in the typed payload when the status is %s', (status) => {
    const payload = buildMoviePayload({ title: 'M', status, rating: 'Like' });
    expect(payload.rating).toBe('Like');
  });

  it.each(statuses)('keeps the rating in the generic payload when the status is %s', (status) => {
    const payload = buildMediaPayload({ title: 'M', mediaType: 'Movie', status, rating: 'SuperLike' });
    expect(payload.rating).toBe('SuperLike');
  });

  it('sends a null rating when none is chosen', () => {
    expect(buildMoviePayload({ title: 'M', status: 'ActivelyExploring', rating: '' }).rating).toBeNull();
    expect(buildMediaPayload({ title: 'M', mediaType: 'Movie', status: 'ActivelyExploring', rating: '' }))
      .not.toHaveProperty('rating');
  });

  it('still drops the completion date unless the status is Completed', () => {
    const inProgress = { title: 'M', mediaType: 'Movie', status: 'ActivelyExploring', dateCompleted: '2026-01-02' };
    expect(buildMoviePayload(inProgress).dateCompleted).toBeNull();
    expect(buildMediaPayload(inProgress)).not.toHaveProperty('dateCompleted');

    const completed = { ...inProgress, status: 'Completed' };
    expect(buildMoviePayload(completed).dateCompleted).toBe('2026-01-02');
    expect(buildMediaPayload(completed).dateCompleted).toBe('2026-01-02');
  });
});
