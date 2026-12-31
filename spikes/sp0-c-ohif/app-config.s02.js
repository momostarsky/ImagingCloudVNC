/** @type {AppTypes.Config} */
// SP0-C S02（CVNA-M0-T09-S02）Spike 运行配置：
// - 仅将默认 DICOMweb 数据源指向本机同源 `/dicomweb`（由 static_server.py 的 BFF 代理注入短期 Bearer）；
// - 不启用 dicomlocal/dicomjson/dicomwebproxy 等额外数据源；
// - 仅用于 spikes/sp0-c-ohif 隔离验证，不进入生产配置或 src/。
window.config = {
  name: 'sp0c-s02-spike-config',
  routerBasename: null,
  extensions: [],
  modes: [],
  customizationService: {},
  showStudyList: true,
  maxNumberOfWebWorkers: 3,
  showWarningMessageForCrossOrigin: true,
  showCPUFallbackMessage: true,
  showLoadingIndicator: true,
  experimentalStudyBrowserSort: false,
  strictZSpacingForVolumeViewport: true,
  groupEnabledModesFirst: true,
  allowMultiSelectExport: false,
  maxNumRequests: {
    interaction: 100,
    thumbnail: 5,
    prefetch: 25,
  },
  showErrorDetails: 'always',
  defaultDataSourceName: 'sp0c',
  dataSources: [
    {
      namespace: '@ohif/extension-default.dataSourcesModule.dicomweb',
      sourceName: 'sp0c',
      configuration: {
        friendlyName: 'SP0-C Local Synthetic DICOMweb',
        name: 'sp0c',
        wadoUriRoot: '/dicomweb',
        qidoRoot: '/dicomweb',
        wadoRoot: '/dicomweb',
        imageRendering: 'wadors',
        thumbnailRendering: 'thumbnail',
        thumbnailRequestStrategy: 'fetch',
        enableStudyLazyLoad: true,
        supportsFuzzyMatching: false,
        supportsWildcard: true,
        staticWado: false,
        singlepart: 'bulkdata,video',
        bulkDataURI: {
          enabled: true,
          relativeResolution: 'studies',
        },
        omitQuotationForMultipartRequest: true,
      },
    },
  ],
  httpErrorHandler: error => {
    // 仅日志输出，不改变状态码或隐藏失败；真实请求结果以 mock/浏览器网络日志为准。
    console.warn('SP0C_HTTP_ERROR', error && error.status);
  },
};
