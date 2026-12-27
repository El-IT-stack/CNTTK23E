FROM node:22-alpine AS base
WORKDIR /app
COPY package*.json ./
RUN npm ci --omit=dev
COPY src ./src
COPY contracts ./contracts
COPY scripts ./scripts
COPY frontend ./frontend
USER node
CMD ["node", "src/api.js"]

FROM base AS grader
USER root
RUN apk add --no-cache docker-cli
CMD ["node", "src/grader.js"]
