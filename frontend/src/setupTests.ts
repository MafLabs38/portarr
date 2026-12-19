import '@testing-library/jest-dom/vitest';

import { cleanup } from '@testing-library/react';
import { Blob as NodeBlob, File as NodeFile } from 'node:buffer';

import { resetMockState, server } from './__mocks__/server';

// The fetch of Node 26 builds the files of a multipart body with the global File and cannot read a jsdom Blob: an upload
// would leave without its file. Node's own FormData, Blob and File work together (defined, not assigned: the setters of
// the jsdom globals write through to the jsdom window, which Vitest reads to convert bodies). The native FormData is
// reached through a parsed body, as Node exports no module for it.
const NativeFormData = (
  await new Response('a=b', { headers: { 'Content-Type': 'application/x-www-form-urlencoded' } }).formData()
).constructor as typeof FormData;
for (const [name, value] of [
  ['FormData', NativeFormData],
  ['Blob', NodeBlob],
  ['File', NodeFile],
] as const) {
  Object.defineProperty(globalThis, name, { value, configurable: true, writable: true });
}

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
afterEach(() => {
  cleanup();
  server.resetHandlers();
  resetMockState();
});
afterAll(() => server.close());
