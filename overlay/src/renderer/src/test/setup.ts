// jest-dom matchers (toBeInTheDocument, ...). Testing Library cleans up after each test by itself
// because `test.globals` is on in vitest.config.mts, which exposes the afterEach it looks for.
import '@testing-library/jest-dom/vitest'
