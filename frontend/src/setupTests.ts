import '@testing-library/jest-dom/vitest';

import { cleanup } from '@testing-library/react';
import { File as NodeFile } from 'node:buffer';

import { resetMockState, server } from './__mocks__/server';

/**
 * jsdom replaces FormData and File with its own classes, while the fetch of Node is undici's. Since Node 26 undici
 * rejects a File of another class when the mock server parses an upload again, so the tests use the native classes.
 */
const nativeFormData = Object.getPrototypeOf(
  await new Response('a=b', { headers: { 'Content-Type': 'application/x-www-form-urlencoded' } }).formData(),
).constructor as typeof FormData;
globalThis.FormData = nativeFormData;
globalThis.File = NodeFile as unknown as typeof File;

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => {
  cleanup();
  server.resetHandlers();
  resetMockState();
});
afterAll(() => server.close());
