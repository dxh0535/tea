export function normalizeWechatPayParams(rawParams = {}) {
  const appId = rawParams.appId || rawParams.AppId;
  const timeStamp = rawParams.timeStamp || rawParams.TimeStamp;
  const nonceStr = rawParams.nonceStr || rawParams.NonceStr;
  const packageValue = rawParams.package || rawParams.Package;
  const signType = rawParams.signType || rawParams.SignType || "RSA";
  const paySign = rawParams.paySign || rawParams.PaySign;
  if (!appId || !timeStamp || !nonceStr || !packageValue || !paySign) return null;
  return { appId, timeStamp, nonceStr, package: packageValue, signType, paySign };
}

export function invokeWechatJsapiPay(rawParams) {
  const params = normalizeWechatPayParams(rawParams);
  if (!params) {
    return Promise.reject(new Error("微信支付参数不完整"));
  }

  return new Promise((resolve, reject) => {
    const invoke = () => {
      if (!window.WeixinJSBridge) {
        reject(new Error("请在微信内打开页面完成支付"));
        return;
      }

      window.WeixinJSBridge.invoke("getBrandWCPayRequest", params, (response) => {
        const message = response?.err_msg || response?.errMsg || "";
        if (message === "get_brand_wcpay_request:ok") {
          resolve(response);
          return;
        }

        if (message.includes("cancel")) {
          reject(new Error("你已取消微信支付"));
          return;
        }

        reject(new Error(`微信支付未完成：${message || "未知错误"}`));
      });
    };

    if (window.WeixinJSBridge) {
      invoke();
      return;
    }

    document.addEventListener("WeixinJSBridgeReady", invoke, { once: true });
    window.setTimeout(() => {
      if (!window.WeixinJSBridge) {
        reject(new Error("请在微信内打开页面完成支付"));
      }
    }, 3000);
  });
}
