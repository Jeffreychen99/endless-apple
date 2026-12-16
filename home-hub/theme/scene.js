(()=>{
 const resolve=({panel,id,label})=>{
  if(document.body.classList.contains('endless-page'))return {kind:'character',section:'Endless Online',title:label||'Watch',root:document.querySelector('main'),panel};
 };
 window.HubSceneAdapter={resolve};
})();
