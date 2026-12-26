// The engine in this page, as WebAssembly. native.js is the other one: the download's, a program behind the page.
import { dotnet } from './framework/dotnet.js';
import * as files from './files.js';

/** The engine, loaded: `heap()` is the memory the numbers handed to the page point into, and `join` gives it the page's functions. */
export async function connect(progress) {
  const [kept, net] = await Promise.all([
    files.read(), dotnet.withModuleConfig({ onDownloadResourceProgress: (n, of) => progress(of ? n / of : 0) }).create(),
  ]);
  return {
    heap: () => net.localHeapViewU8(),
    async join(page) {
      net.setModuleImports('page', page);
      const app = (await net.getAssemblyExports('BitSorter.Browser.dll')).BitSorter.Browser.App;
      for (const [name, text] of kept) app.PutFile(name, text);
      return app;
    },
  };
}
