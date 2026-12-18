const path = require('path');
const { getDefaultConfig } = require('expo/metro-config');

/** @type {import('expo/metro-config').MetroConfig} */
const config = getDefaultConfig(__dirname);

// The ASP.NET Core server (server/) is a separate .NET project. Its bin/obj folders contain thousands of
// build files that Metro must not crawl, watch or bundle.
const escape = text => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
const serverDir = escape(path.resolve(__dirname, 'server')).replace(/\\\\|\//g, '[\\\\/]');
config.resolver.blockList = [new RegExp(`^${serverDir}[\\\\/].*`)];

module.exports = config;
