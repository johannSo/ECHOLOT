FROM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build

FROM node:24-alpine
WORKDIR /app
COPY --from=build /app/dist ./dist
COPY start.mjs ./
ENV LISTEN=0.0.0.0 PORT=4280
EXPOSE 4280
USER node
CMD ["node", "start.mjs", "--no-open"]
