import {readFile} from 'node:fs/promises';
import {createHash} from 'node:crypto';
export async function handleItemIcon(req,res,url,directory){
 const npc=url.pathname.startsWith('/eo-npc-icons/');
 if(!npc&&!url.pathname.startsWith('/eo-item-icons/'))return false;
 directory??=new URL(npc?'./public/eo-npc-icons/':'./public/eo-item-icons/',import.meta.url);
 const match=/^\/eo-(?:item|npc)-icons\/([1-9]\d{0,4})\.png$/.exec(url.pathname);
 if(!match||Number(match[1])>64008||req.method!=='GET'){res.writeHead(404);res.end();return true;}
 try{
  const data=await readFile(new URL(match[1]+'.png',directory));
  const etag='"'+createHash('sha256').update(data).digest('hex').slice(0,24)+'"';
  const headers={'Content-Type':'image/png','Cache-Control':'public, max-age=86400','ETag':etag,'X-Content-Type-Options':'nosniff'};
  if(req.headers['if-none-match']===etag){res.writeHead(304,headers);res.end();}
  else{res.writeHead(200,{...headers,'Content-Length':data.length});res.end(data);}
 }catch(error){if(error.code!=='ENOENT')throw error;res.writeHead(404,{'Cache-Control':'no-store'});res.end();}
 return true;
}
