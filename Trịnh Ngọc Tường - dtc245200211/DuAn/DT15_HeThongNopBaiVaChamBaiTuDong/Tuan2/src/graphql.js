const { buildSchema, parse, validate, execute, getOperationAST } = require('graphql');
const assignments = require('./assignments');
const schema = buildSchema(`
  type Submission { id: ID!, status: String!, verdict: String!, language: String!, totalScore: Float! }
  type Assignment { id: ID!, weekNo: Int!, title: String!, description: String!, isOpen: Boolean!, submissionCount: Int!, submissions(limit: Int = 20): [Submission!]! }
  input AssignmentInput { week_no: Int!, title: String!, description: String!, time_limit_ms: Int!, is_open: Boolean! }
  type Query { assignments: [Assignment!]!, assignment(id: ID!): Assignment, submission(id: ID!): Submission }
  type Mutation {
    createAssignment(input: AssignmentInput!): Assignment
    setAssignmentOpen(id: ID!, isOpen: Boolean!): Assignment
    deleteAssignment(id: ID!): Boolean
  }
`);
// Giới hạn tổng số node chặn cả truy vấn sâu và việc nhân rộng bằng alias/fragment.
function nodeCount(node) {
  if (!node || typeof node !== 'object') return 0;
  return 1 + Object.entries(node).filter(([key]) => key !== 'loc')
    .reduce((sum, [, value]) => sum + (Array.isArray(value) ? value.reduce((n, x) => n + nodeCount(x), 0) : nodeCount(value)), 0);
}
function graphqlHandler(store) {
  return async (req, res, next) => {
    const { query, variables, operationName } = req.body;
    if (typeof query !== 'string' || !query.trim() || query.length > 8000 || (variables != null && (typeof variables !== 'object' || Array.isArray(variables)))) {
      return res.status(400).json({ errors: [{ message: 'Invalid GraphQL request' }] });
    }
    let document;
    try { document = parse(query); }
    catch (error) { return res.status(400).json({ errors: [{ message: error.message }] }); }
    const errors = validate(schema, document);
    if (nodeCount(document) > 250) errors.push(new Error('Query exceeds 250 AST nodes'));
    const operation = getOperationAST(document, operationName);
    if (!operation || !['query','mutation'].includes(operation.operation)) errors.push(new Error('Select one query or mutation operation'));
    if (errors.length) return res.status(400).json({ errors: errors.map(e => ({ message: e.message })) });
    // Batching: tất cả resolver cùng dùng 1 lần tải bài tập và 1 GROUP BY.
    let data;
    let recentSubmissions;
    const submissions = () => recentSubmissions ||= store.submissions(req.user);
    const shapeSubmission = s => ({ ...s, totalScore: Number(s.total_score) });
    function shape(a, count = 0) {
      return { ...a, weekNo: a.week_no, isOpen: a.is_open, submissionCount: count,
        submissions: async ({ limit = 20 }) => {
          if (!Number.isInteger(limit) || limit < 1 || limit > 100) throw assignments.fault(400, 'INVALID_LIMIT', 'limit phải từ 1 đến 100');
          return (await submissions()).filter(s => s.assignment_id === a.id).slice(0,limit).map(shapeSubmission);
        }
      };
    }
    async function load() {
      if (!data) data = Promise.all([store.assignments(), store.counts(req.user)]).then(([items, counts]) => {
        const byId = new Map(counts.map(c => [c.assignment_id, Number(c.count)]));
        return items.map(a => shape(a, byId.get(a.id) || 0));
      });
      return data;
    }
    try {
      const result = await execute({ schema, document, variableValues: variables, operationName,
        rootValue: {
          assignments: load, assignment: async ({ id }) => (await load()).find(a => a.id === id) || null,
          submission: async ({ id }) => { const s = await store.submission(id,req.user); return s ? shapeSubmission(s) : null; },
          createAssignment: async ({ input }) => shape(await assignments.create(store,req.user,input)),
          setAssignmentOpen: async ({ id,isOpen }) => shape(await assignments.update(store,req.user,id,{is_open:isOpen},true)),
          deleteAssignment: async ({ id }) => { await assignments.remove(store,req.user,id); return true; }
        } });
      if (result.errors) result.errors = result.errors.map(e => ({ message: e.originalError && !e.originalError.status ? 'Unable to resolve data' : e.message,
        ...(e.originalError?.status ? { extensions: { code: e.originalError.code, status: e.originalError.status } } : {}) }));
      res.status(result.errors && !result.data ? 400 : 200).json(result);
    } catch (error) { next(error); }
  };
}
module.exports = { graphqlHandler };
