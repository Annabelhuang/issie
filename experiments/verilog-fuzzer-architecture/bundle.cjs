const webpack = require('webpack');
const config = require('./webpack.cjs');

webpack(config, (error, stats) => {
  if (error) {
    console.error(error);
    process.exitCode = 1;
  } else {
    console.log(stats.toString({ colors: false, modules: false }));
    if (stats.hasErrors()) process.exitCode = 1;
  }
});
