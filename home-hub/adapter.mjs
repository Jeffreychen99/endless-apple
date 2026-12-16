import {Endless} from './projects.mjs';
import {readFile} from 'node:fs/promises';
import {handleItemIcon} from './item-icons.mjs';
import {EO_PLAYTEST_INSTRUCTIONS} from './eo-scope.mjs';
export {gateway} from './gateway.mjs';
export const timing='/api/eo-chat/timing';
export function create({root,token,ChatBridge,handleChat}){
 const game=new Endless(root);
 const chat=new ChatBridge(root,{workspace:game.project,fileName:'endless-chat.json',developerInstructions:EO_PLAYTEST_INSTRUCTIONS,unattendedPlaytest:true});
 game.beforeStop=()=>chat.stop();
 return {
  close:()=>chat.close(),
  async handle(req,res,url){
   if(await handleItemIcon(req,res,url))return true;
   if(req.method==='GET'&&['/endless','/endless.js'].includes(url.pathname)){
    const html=url.pathname==='/endless';
    const file=await readFile(new URL(html?'public/endless.html':'public/endless.js',import.meta.url));
    res.writeHead(200,{'Content-Type':html?'text/html; charset=utf-8':'text/javascript','Cache-Control':'no-cache'});res.end(file);
    return true;
   }
   return await game.handle(req,res,url,token)||await handleChat(req,res,url,chat,token,'/api/eo-chat/');
  }
 };
}

export async function transform(code){
 let groups={};
 try{groups=JSON.parse(await readFile(new URL('membership.local.json',import.meta.url),'utf8'))}
 catch(error){if(error.code!=='ENOENT')throw error}
 return code+'\n;window.HubHuntMembership='+JSON.stringify(groups)+';';
}
