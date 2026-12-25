const path = require('path');
const { getDefaultConfig } = require('expo/metro-config');

/**
 * Expo SDK 56 Metro config.
 *
 * - Prefer `expo/metro-config` defaults (sourceExts already include ts/tsx/mjs/cjs).
 * - Do not set monorepo-wide `watchFolders` / `nodeModulesPaths` — SDK 52+ configures
 *   those automatically; SDK 56 on-demand filesystem resolves out-of-root links without
 *   watching the entire repo.
 * - Cap workers to match `npm start --max-workers=2` (stable on constrained machines).
 */
const projectRoot = __dirname;
const config = getDefaultConfig(projectRoot);

// Nested @expo/metro metro-runtime is excluded from the file map by blockList.
config.resolver.emptyModulePath = path.resolve(
  projectRoot,
  'node_modules/metro-runtime/src/modules/empty-module.js',
);

config.maxWorkers = 2;

// Metro selects the watcher from resolver.useWatchman
// (metro/src/node-haste/DependencyGraph/createFileMap.js).
// Expo SDK 58 rewrites `true` to null and then treats it as false, so use 1.
// Do not set watcher.watchman to a boolean: Metro always reads watcher.watchman.deferStates.
config.resolver.useWatchman = false;

// pretty-format 30 publishes an ESM wrapper (`build/index.mjs`) that does
// `import cjsModule from './index.js'` and then reads `cjsModule.default`.
// Metro web interop makes that default undefined, so expo winter/HMR throws
// during client startup and the POS UI never mounts (SSR loader stays on screen).
const upstreamResolveRequest = config.resolver.resolveRequest;
config.resolver.resolveRequest = (context, moduleName, platform) => {
  const resolve =
    typeof upstreamResolveRequest === 'function'
      ? upstreamResolveRequest
      : context.resolveRequest;
  const resolved = resolve(context, moduleName, platform);
  if (
    resolved &&
    resolved.type === 'sourceFile' &&
    typeof resolved.filePath === 'string' &&
    resolved.filePath.replace(/\\/g, '/').endsWith('/pretty-format/build/index.mjs')
  ) {
    return {
      ...resolved,
      filePath: path.join(path.dirname(resolved.filePath), 'index.js'),
    };
  }
  return resolved;
};

// Watch only the POS app folder so the Node watcher opens fewer directory handles.
config.watchFolders = [__dirname];

/**
 * Escape a filesystem path for a RegExp that matches both separators.
 * Metro's Windows watcher tests patterns against forward-slash paths
 * (`posixPathMatchesPattern`); the resolver still sees backslashes.
 */
function escapePathForRegex(filePath) {
  return filePath
    .replace(/\\/g, '/')
    .replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
    .replace(/\//g, '[/\\\\]');
}

// Only block project-local trees — never `node_modules/**/dist` (breaks react-native-web etc.).
// `.expo` and `web-build` match .watchmanconfig. The blockList still applies
// when Watchman is unavailable and Metro falls back to the Node watcher.
const projectLocalBlock = new RegExp(
  `^${escapePathForRegex(projectRoot)}[/\\\\](\\.expo|dist|web-build|archive|examples|coverage)([/\\\\]|$)`
);

const defaultBlockList = config.resolver.blockList;
config.resolver.blockList = [
  ...(Array.isArray(defaultBlockList)
    ? defaultBlockList
    : defaultBlockList
      ? [defaultBlockList]
      : []),
  projectLocalBlock,
  /\.expo[/\\].*/,
];

// Keep Error / Hermes stack frames readable in production minify.
config.transformer.minifierConfig = {
  ...config.transformer.minifierConfig,
  keep_fnames: true,
  mangle: {
    ...(config.transformer.minifierConfig?.mangle ?? {}),
    keep_fnames: true,
  },
};

// Expo SDK 58 clears the shared SSR module registry from the loader-graph
// listener on every watched-file event, including files that are not in that
// graph. An in-flight static render then throws "Requiring unknown module".
// https://github.com/expo/expo/issues/55246
function patchExpoLoaderGraphInvalidation() {
  if (process.env.JEST_WORKER_ID || process.env.NODE_ENV === 'test') {
    return;
  }
  let MetroBundlerDevServer;
  try {
    ({
      MetroBundlerDevServer,
    } = require('@expo/cli/build/src/start/server/metro/MetroBundlerDevServer'));
  } catch {
    return;
  }
  const proto = MetroBundlerDevServer?.prototype;
  if (
    !proto ||
    proto.__regkasseLoaderGraphPatched ||
    typeof proto.setupLoaderGraphListener !== 'function'
  ) {
    return;
  }
  const original = proto.setupLoaderGraphListener;
  proto.setupLoaderGraphListener = function setupLoaderGraphListener(
    graphId,
    resolvedEntryFilePath,
    graph,
  ) {
    if (this.loaderGraphListeners?.has(graphId) || !this.metro) {
      return original.call(this, graphId, resolvedEntryFilePath, graph);
    }
    const deltaBundler = this.metro.getBundler().getDeltaBundler();
    const originalListen = deltaBundler.listen;
    deltaBundler.listen = function listenWithoutModuleClear(listenGraph, onChange) {
      return originalListen.call(this, listenGraph, (changeEvent) => {
        const clearModules = globalThis.__c;
        globalThis.__c = undefined;
        try {
          return onChange(changeEvent);
        } finally {
          globalThis.__c = clearModules;
        }
      });
    };
    try {
      return original.call(this, graphId, resolvedEntryFilePath, graph);
    } finally {
      deltaBundler.listen = originalListen;
    }
  };
  proto.__regkasseLoaderGraphPatched = true;
}

patchExpoLoaderGraphInvalidation();

module.exports = config;
