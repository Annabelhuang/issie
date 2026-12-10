const {contextBridge,ipcRenderer}=require('electron');
contextBridge.exposeInMainWorld('failures',{
  list:()=>ipcRenderer.invoke('issie:failure-list'),
  replay:index=>ipcRenderer.invoke('issie:failure-replay',index)
});
