const path = require('node:path');
const webpack = require('webpack');
const root = path.resolve(__dirname, '../..');
const output = path.join(root, 'build-fable/fuzzer-architecture');

module.exports = {
  mode: 'development',
  target: 'web',
  devtool: false,
  entry: path.join(output, 'Program.fs.js'),
  output: { path: output, filename: 'poc.bundle.cjs' },
  optimization: { minimize: false },
  module: { rules: [
    { test: /\.css$/, use: ['style-loader', 'css-loader'] },
    { test: /\.(png|svg|gif|jpe?g)$/, type: 'asset/resource' },
  ] },
  plugins: [new webpack.DefinePlugin({ __static: JSON.stringify('static') })],
};
