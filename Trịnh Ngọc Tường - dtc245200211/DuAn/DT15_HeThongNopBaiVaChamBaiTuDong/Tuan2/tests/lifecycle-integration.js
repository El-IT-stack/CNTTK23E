const assert=require('node:assert/strict');
const base=process.env.TEST_BASE_URL||'http://127.0.0.1:5080';
async function login(username) {
  const r=await fetch(base+'/api/auth/login',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({username,password:'123'})});
  assert.equal(r.status,200); return (await r.json()).token;
}
async function main() {
  const lecturer=await login('giangvien'), student=await login('tuongdtc');
  async function request(url,method,token,body) {
    const r=await fetch(base+url,{method,headers:{Authorization:`Bearer ${token}`,'Content-Type':'application/json'},body:body===undefined?undefined:JSON.stringify(body)});
    return {status:r.status,location:r.headers.get('location'),data:r.status===204?null:await r.json()};
  }
  const list=await request('/api/assignments','GET',lecturer);
  const occupied=new Set(list.data.map(a=>a.week_no));
  const week=Array.from({length:46},(_,i)=>i+7).find(n=>!occupied.has(n));
  assert.ok(week,'Need a free week number for lifecycle test');
  const input={week_no:week,title:'Lifecycle test tạm',description:'Đề kiểm chứng, được xóa khi kết thúc',time_limit_ms:2000,is_open:true};
  let id;
  try {
    const created=await request('/graphql','POST',lecturer,{query:'mutation New($input:AssignmentInput!){createAssignment(input:$input){id}}',variables:{input}});
    assert.ok(!created.data.errors); id=created.data.data.createAssignment.id;
    const url='/api/assignments/'+id;
    const source={language:'PYTHON',source_code:'print(5)'};
    assert.equal((await request(url+'/submissions','POST',student,source)).data.code,'NO_TESTCASES');
    assert.equal((await request(url+'/testcases','POST',lecturer,{input_data:'2 3',expected_output:'5',score_weight:10,is_hidden:false})).status,201);
    for(let i=0;i<2;i++) assert.equal((await request(url,'PUT',lecturer,{...input,title:'PUT replacement'})).status,200);
    const closed=await request('/graphql','POST',lecturer,{query:'mutation Close($id:ID!){setAssignmentOpen(id:$id,isOpen:false){isOpen}}',variables:{id}});
    assert.equal(closed.data.data.setAssignmentOpen.isOpen,false);
    assert.equal((await request(url+'/submissions','POST',student,source)).status,409);
    assert.equal((await request(url,'PATCH',lecturer,{is_open:true})).status,200);
    assert.equal((await request(url,'DELETE',lecturer)).status,204);
    assert.equal((await request(url,'GET',lecturer)).status,404); id=null;
    const rest=await request('/api/assignments','POST',lecturer,input);
    assert.equal(rest.status,201); assert.equal(rest.location,'/api/assignments/'+rest.data.id); id=rest.data.id;
    const deleted=await request('/graphql','POST',lecturer,{query:'mutation Remove($id:ID!){deleteAssignment(id:$id)}',variables:{id}});
    assert.equal(deleted.data.data.deleteAssignment,true); id=null;
    assert.equal((await request('/api/assignments/'+list.data[0].id,'DELETE',lecturer)).status,409);
    console.log(JSON.stringify({passed:true,postgresql:true,rest:['POST 201 + Location','PUT repeat 200','PATCH 200','DELETE 204','GET 404','conflict 409'],graphql:['createAssignment','setAssignmentOpen','deleteAssignment'],temporaryAssignmentsRemoved:true},null,2));
  } finally { if(id) await request('/api/assignments/'+id,'DELETE',lecturer); }
}
main().catch(e=>{console.error(e);process.exitCode=1;});
